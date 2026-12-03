using System.Collections.Concurrent;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Agents.Runtime;
using TaskPilot.Domain.Agents.Runtime.Abstractions;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Runtime;

/// <summary>
/// A tiny service container for the runtime tests (Domain.Tests has no DI container package): singletons are shared, scoped
/// factories run once per scope. <c>IEnumerable&lt;IAgentRunHandler&gt;</c> resolves to <see cref="Handlers"/>.
/// </summary>
internal sealed class TestServices : IServiceScopeFactory
{
    private readonly Dictionary<Type, Func<TestScope, object>> _scoped = [];
    private readonly Dictionary<Type, object> _singletons = [];

    public List<IAgentRunHandler> Handlers { get; } = [];

    public List<TestScope> Scopes { get; } = [];

    public TestServices Singleton<T>(T instance)
        where T : class
    {
        _singletons[typeof(T)] = instance;
        return this;
    }

    public TestServices Scoped<T>(Func<TestScope, T> factory)
        where T : class
    {
        _scoped[typeof(T)] = factory;
        return this;
    }

    public IServiceScope CreateScope()
    {
        var scope = new TestScope(this);
        lock (Scopes)
        {
            Scopes.Add(scope);
        }

        return scope;
    }

    internal object? Resolve(TestScope scope, Type type)
    {
        if (type == typeof(IServiceScopeFactory))
        {
            return this;
        }

        if (type == typeof(IEnumerable<IAgentRunHandler>))
        {
            return Handlers.ToArray();
        }

        if (_singletons.TryGetValue(type, out var singleton))
        {
            return singleton;
        }

        return _scoped.TryGetValue(type, out var factory) ? factory(scope) : null;
    }
}

internal sealed class TestScope(TestServices services) : IServiceScope, IServiceProvider, IAsyncDisposable
{
    private readonly ConcurrentDictionary<Type, object?> _instances = new();

    public IServiceProvider ServiceProvider => this;

    public object? GetService(Type serviceType) => _instances.GetOrAdd(serviceType, t => services.Resolve(this, t));

    public void Dispose()
    {
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;
}

/// <summary>
/// The shared "database" of the runtime tests: one stored instance ("row") per run with a row version, what units of work
/// committed, and a timeline of commits and model calls so ordering can be asserted. Tests hold the stored instances (what
/// <see cref="Add"/> returns) and may change them directly, like a write by another process; the code under test only sees
/// per-scope copies (<see cref="FakeAgentRunRepository"/>), as with EF (review 1 R1-06: fakes stop hiding tracking).
/// </summary>
internal sealed class RuntimeStore
{
    public ConcurrentDictionary<AgentRunId, AgentRun> Runs { get; } = new();

    public ConcurrentDictionary<AgentRunId, long> Versions { get; } = new();

    public List<string> CommittedEffects { get; } = [];

    /// <summary>Every domain event a commit saw (EfUnitOfWork dispatches them, then clears them).</summary>
    public List<IDomainEvent> Events { get; } = [];

    public List<string> Timeline { get; } = [];

    /// <summary>Errors the next checked saves (any scope) answer with, then success.</summary>
    public ConcurrentQueue<DomainError> SaveFailures { get; } = new();

    /// <summary>Runs before each checked save (any scope), before the failures above: lets a test write "concurrently".</summary>
    public Action<int>? BeforeSave { get; set; }

    public int Commits;

    public int Discards;

    public int SaveAttempts;

    public void Note(string entry)
    {
        lock (Timeline)
        {
            Timeline.Add(entry);
        }
    }

    public string[] TimelineSnapshot()
    {
        lock (Timeline)
        {
            return [.. Timeline];
        }
    }

    public AgentRun Add(AgentRun run)
    {
        run.ClearDomainEvents();
        Runs[run.Id] = run;
        Versions[run.Id] = 1;
        return run;
    }

    /// <summary>A write by another process: bumps the row version so a tracked copy loaded earlier conflicts.</summary>
    public void Touch(AgentRunId id) => Versions.AddOrUpdate(id, 1, (_, v) => v + 1);

    public long VersionOf(AgentRunId id) => Versions.GetOrAdd(id, 1);
}

/// <summary>What one scope's unit of work tracks: the run copies it loaded (with their versions), the ones marked updated.</summary>
internal sealed class RunTracking
{
    public Dictionary<AgentRunId, (AgentRun Run, long Version)> Loaded { get; } = [];

    public HashSet<AgentRunId> Updated { get; } = [];

    public void Clear()
    {
        Loaded.Clear();
        Updated.Clear();
    }
}

/// <summary>
/// <see cref="IAgentRunRepository"/> over <see cref="RuntimeStore"/> with EF-like tracking per scope: a tracked read returns this
/// scope's copy of the stored run (the same copy until DiscardChanges); the untracked <see cref="GetByTaskAsync"/> returns copies
/// that are not tracked; <see cref="UpdateAsync"/> refuses an instance this scope did not hand out, like the EF repository
/// refuses a detached aggregate (R1-06).
/// </summary>
internal sealed class FakeAgentRunRepository(RuntimeStore store, RunTracking tracking) : IAgentRunRepository
{
    public Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Track(id));

    public Task AddAsync(AgentRun run, CancellationToken cancellationToken = default)
    {
        store.Add(run);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default)
    {
        if (!tracking.Loaded.TryGetValue(run.Id, out var loaded) || !ReferenceEquals(loaded.Run, run))
        {
            throw new InvalidOperationException("Detached aggregate: load it tracked before updating it.");
        }

        tracking.Updated.Add(run.Id);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default)
    {
        store.Runs.TryRemove(run.Id, out _);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgentRun>>(
            [.. store.Runs.Values.Where(r => r.TaskItemId == taskItemId && r.IsActive).Select(r => Track(r.Id)!)]);

    public Task<IReadOnlyList<AgentRun>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgentRun>>(
            [.. store.Runs.Values.Where(r => r.TaskItemId == taskItemId).Select(AggregateCopy.Of)]);

    public Task<IReadOnlyList<AgentRun>> GetStaleAsync(
        DateTimeOffset queuedBefore,
        DateTimeOffset heartbeatBefore,
        int max,
        CancellationToken cancellationToken = default)
    {
        var predicate = AgentRunStaleness.Predicate(queuedBefore, heartbeatBefore).Compile();
        return Task.FromResult<IReadOnlyList<AgentRun>>(
            [.. store.Runs.Values.Where(predicate).OrderBy(r => r.QueuedAt).Take(max).Select(r => Track(r.Id)!)]);
    }

    private AgentRun? Track(AgentRunId id)
    {
        lock (tracking)
        {
            if (tracking.Loaded.TryGetValue(id, out var loaded))
            {
                return loaded.Run;
            }

            if (!store.Runs.TryGetValue(id, out var stored))
            {
                return null;
            }

            var copy = AggregateCopy.Of(stored);
            tracking.Loaded[id] = (copy, store.VersionOf(id));
            return copy;
        }
    }
}

/// <summary>Copies aggregates field by field (lists copied, pending events dropped), like a load and a save through EF.</summary>
internal static class AggregateCopy
{
    private static readonly MethodInfo MemberwiseCloneMethod =
        typeof(object).GetMethod("MemberwiseClone", BindingFlags.Instance | BindingFlags.NonPublic)!;

    public static T Of<T>(T source)
        where T : AggregateRoot<AgentRunId>
    {
        var copy = (T)MemberwiseCloneMethod.Invoke(source, null)!;
        foreach (var field in Fields(source.GetType()))
        {
            if (IsList(field.FieldType))
            {
                field.SetValue(copy, Activator.CreateInstance(field.FieldType, field.GetValue(source)));
            }
        }

        copy.ClearDomainEvents();
        return copy;
    }

    /// <summary>Writes every field of <paramref name="source"/> into <paramref name="target"/> (the stored row).</summary>
    public static void Into<T>(T source, T target)
        where T : AggregateRoot<AgentRunId>
    {
        foreach (var field in Fields(source.GetType()))
        {
            var value = field.GetValue(source);
            field.SetValue(target, IsList(field.FieldType) && value is not null ? Activator.CreateInstance(field.FieldType, value) : value);
        }

        target.ClearDomainEvents();
    }

    private static bool IsList(Type type) => type.IsGenericType && type.GetGenericTypeDefinition() == typeof(List<>);

    private static IEnumerable<FieldInfo> Fields(Type type)
    {
        for (var current = type; current is not null && current != typeof(object); current = current.BaseType)
        {
            foreach (var field in current.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                yield return field;
            }
        }
    }
}

/// <summary>Effects a handler stages in its scope; committed only by that scope's unit of work, dropped by DiscardChanges.</summary>
internal sealed class EffectSink
{
    public List<string> Pending { get; } = [];

    public void Stage(string effect) => Pending.Add(effect);
}

/// <summary>
/// Per-scope unit of work over <see cref="RuntimeStore"/>: a save checks the version of every run the scope updated (a
/// mismatch answers PreconditionFailed and writes nothing), writes those runs into the stored rows (bumping their versions),
/// records "commit:&lt;status of every stored run&gt;" on the timeline, moves the scope's staged effects to
/// <see cref="RuntimeStore.CommittedEffects"/> and clears the copies' events (as EfUnitOfWork does after dispatch).
/// </summary>
internal sealed class TestUnitOfWork(RuntimeStore store, EffectSink effects, RunTracking tracking) : IOptimisticUnitOfWork
{
    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull =>
        aggregate is AgentRun run && tracking.Loaded.TryGetValue(run.Id, out var loaded) ? loaded.Version : 1;

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        var saved = await SaveCheckedAsync(cancellationToken);
        return saved.IsSuccess ? 1 : throw new InvalidOperationException(saved.Error.Code);
    }

    public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull
    {
        if (aggregate is AgentRun run && tracking.Loaded.ContainsKey(run.Id))
        {
            tracking.Loaded[run.Id] = (run, expectedVersion);
            tracking.Updated.Add(run.Id);
        }

        return SaveCheckedAsync(cancellationToken);
    }

    public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
    {
        var attempt = Interlocked.Increment(ref store.SaveAttempts);
        store.BeforeSave?.Invoke(attempt);
        if (store.SaveFailures.TryDequeue(out var error))
        {
            return Task.FromResult(Result.Failure(error));
        }

        lock (store)
        {
            var updated = tracking.Updated.Select(id => (Id: id, tracking.Loaded[id].Run, tracking.Loaded[id].Version)).ToList();
            if (updated.Any(u => store.VersionOf(u.Id) != u.Version))
            {
                return Task.FromResult(Result.Failure(ConcurrencyErrors.PreconditionFailed));
            }

            lock (store.Events)
            {
                store.Events.AddRange(tracking.Loaded.Values.SelectMany(l => l.Run.DomainEvents));
            }

            foreach (var (id, run, _) in updated)
            {
                if (store.Runs.TryGetValue(id, out var row))
                {
                    AggregateCopy.Into(run, row);
                }

                store.Touch(id);
                tracking.Loaded[id] = (run, store.VersionOf(id));
            }

            foreach (var loaded in tracking.Loaded.Values)
            {
                loaded.Run.ClearDomainEvents();
            }

            tracking.Updated.Clear();
            Interlocked.Increment(ref store.Commits);
            store.Note("commit:" + string.Join(",", store.Runs.Values.Select(r => r.Status)));
            lock (store.CommittedEffects)
            {
                store.CommittedEffects.AddRange(effects.Pending);
            }

            effects.Pending.Clear();
        }

        return Task.FromResult(Result.Success());
    }

    public void DiscardChanges()
    {
        Interlocked.Increment(ref store.Discards);
        effects.Pending.Clear();
        lock (tracking)
        {
            tracking.Clear();
        }
    }
}

internal sealed class FakeAgentRunDispatcher : IAgentRunDispatcher
{
    public List<(AgentRunId RunId, int Attempt)> Published { get; } = [];

    public Task DispatchAsync(AgentRunId agentRunId, int attempt, CancellationToken cancellationToken = default)
    {
        Published.Add((agentRunId, attempt));
        return Task.CompletedTask;
    }
}

internal sealed class FakeTemplateStore : IPromptTemplateStore
{
    public Dictionary<string, string> Templates { get; } = new(StringComparer.Ordinal)
    {
        ["test.v1"] = "You are a test agent. Answer with JSON.",
    };

    public string GetTemplate(PromptTemplateId id) =>
        Templates.TryGetValue(id.ToString(), out var text) ? text : throw new KeyNotFoundException(id.ToString());
}

internal sealed class RecordingRuntimeLog : IAgentRunLog
{
    /// <summary>Every LLM call line: <c>Attempt</c> is the call number inside the structured call, <c>RunAttempt</c> the run's.</summary>
    public List<(AgentRunId RunId, int Attempt, string? Model, TokenUsage? Usage, string Outcome, int RunAttempt)> Calls { get; } = [];

    /// <summary>Every Information and Warning line, as "event|detail".</summary>
    public List<string> Lines { get; } = [];

    /// <summary>Every Detail (Debug, Development only) text.</summary>
    public List<string> Details { get; } = [];

    public void LlmCall(AgentRunId runId, int runAttempt, int callNumber, string? model, TokenUsage? usage, TimeSpan latency, string outcome)
    {
        lock (Calls)
        {
            Calls.Add((runId, callNumber, model, usage, outcome, runAttempt));
        }
    }

    public void Information(string eventName, AgentRunId? runId = null, string? detail = null) => Add(Lines, $"{eventName}|{detail}");

    public void Warning(string eventName, AgentRunId? runId = null, string? detail = null) => Add(Lines, $"{eventName}|{detail}");

    public void Detail(AgentRunId runId, string kind, string text) => Add(Details, text);

    private static void Add(List<string> list, string text)
    {
        lock (list)
        {
            list.Add(text);
        }
    }
}

/// <summary>The structured output the runtime tests ask for.</summary>
internal sealed record TestOutput(string Answer);

/// <summary>
/// A provider client scripted per test: each call takes the next step (or repeats the last one). Every request is recorded and
/// every call is noted on the store's timeline.
/// </summary>
internal sealed class ScriptedLlmClient(RuntimeStore? store = null) : ILlmClient
{
    private readonly Queue<Func<LlmRequest, CancellationToken, Task<LlmResult<TestOutput>>>> _steps = new();
    private Func<LlmRequest, CancellationToken, Task<LlmResult<TestOutput>>>? _last;

    public List<LlmRequest> Requests { get; } = [];

    public ScriptedLlmClient Then(Func<LlmRequest, CancellationToken, Task<LlmResult<TestOutput>>> step)
    {
        _steps.Enqueue(step);
        return this;
    }

    public ScriptedLlmClient ThenReturn(LlmResult<TestOutput> result) => Then((_, _) => Task.FromResult(result));

    /// <summary>A call that only ends when its token is cancelled (a slow model).</summary>
    public ScriptedLlmClient ThenHang() => Then(async (_, token) =>
    {
        await Task.Delay(Timeout.Infinite, token);
        throw new InvalidOperationException("unreachable");
    });

    public async Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken)
    {
        lock (Requests)
        {
            Requests.Add(request);
        }

        store?.Note("call");
        var step = _steps.Count > 0 ? _steps.Dequeue() : _last ?? throw new InvalidOperationException("No scripted answer left.");
        _last = step;
        return (LlmResult<T>)(object)await step(request, cancellationToken);
    }

    public static LlmResult<TestOutput> Ok(string answer = "ok", long input = 10, long output = 5, string model = "test-model") =>
        LlmResult.Success(new LlmCompletion<TestOutput>(
            new TestOutput(answer), $"{{\"answer\":\"{answer}\"}}", RunUsage(input, output), model));

    public static LlmResult<TestOutput> Invalid(string detail = "$.answer", string raw = "RAW-MODEL-TEXT-not-json", long input = 10, long output = 5) =>
        LlmResult.Fail<TestOutput>(LlmFailure.InvalidOutput(raw, detail, RunUsage(input, output), "test-model"));

    public static LlmResult<TestOutput> Fail(DomainError error) => LlmResult.Fail<TestOutput>(error);

    private static TokenUsage RunUsage(long input, long output) =>
        TokenUsage.Create(input, output).Value;
}

/// <summary>A factory handing out one scripted client.</summary>
internal sealed class ScriptedClientFactory(ILlmClient client) : ILlmClientFactory
{
    public ILlmClient Create(AiProviderConfig configuration) => client;
}

/// <summary>
/// A <see cref="TimeProvider"/> whose time only moves when the test calls <see cref="Advance"/>; due timers (Task.Delay,
/// CancellationTokenSource timeouts) fire in order on the advancing thread.
/// </summary>
internal sealed class ManualTimeProvider(DateTimeOffset start) : TimeProvider
{
    private readonly object _lock = new();
    private readonly List<ManualTimer> _timers = [];
    private DateTimeOffset _now = start;

    public override DateTimeOffset GetUtcNow()
    {
        lock (_lock)
        {
            return _now;
        }
    }

    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override long GetTimestamp() => GetUtcNow().UtcTicks;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var timer = new ManualTimer(this, callback, state);
        timer.Change(dueTime, period);
        return timer;
    }

    public void Advance(TimeSpan by)
    {
        DateTimeOffset target;
        lock (_lock)
        {
            target = _now + by;
        }

        while (true)
        {
            ManualTimer? next;
            lock (_lock)
            {
                next = _timers.Where(t => t.DueAt is { } due && due <= target).OrderBy(t => t.DueAt).FirstOrDefault();
                if (next is null)
                {
                    _now = target;
                    return;
                }

                _now = next.DueAt!.Value;
                next.Reschedule();
            }

            next.Fire();
        }
    }

    internal void Track(ManualTimer timer, bool active)
    {
        lock (_lock)
        {
            _timers.Remove(timer);
            if (active)
            {
                _timers.Add(timer);
            }
        }
    }

    internal sealed class ManualTimer(ManualTimeProvider owner, TimerCallback callback, object? state) : ITimer
    {
        public DateTimeOffset? DueAt { get; private set; }

        private TimeSpan _period = Timeout.InfiniteTimeSpan;

        public bool Change(TimeSpan dueTime, TimeSpan period)
        {
            _period = period;
            DueAt = dueTime == Timeout.InfiniteTimeSpan ? null : owner.GetUtcNow() + dueTime;
            owner.Track(this, DueAt is not null);
            return true;
        }

        // Called under the owner's lock.
        internal void Reschedule()
        {
            DueAt = _period == Timeout.InfiniteTimeSpan || _period <= TimeSpan.Zero ? null : DueAt + _period;
            if (DueAt is null)
            {
                owner._timers.Remove(this);
            }
        }

        internal void Fire() => callback(state);

        public void Dispose()
        {
            DueAt = null;
            owner.Track(this, false);
        }

        public ValueTask DisposeAsync()
        {
            Dispose();
            return ValueTask.CompletedTask;
        }
    }
}

internal static class Eventually
{
    /// <summary>Waits (real time, at most 5 s) until <paramref name="condition"/> holds; background loops run on other threads.</summary>
    public static async Task TrueAsync(Func<bool> condition, string because)
    {
        for (var i = 0; i < 500; i++)
        {
            if (condition())
            {
                return;
            }

            await Task.Delay(10);
        }

        Assert.Fail("Timed out waiting: " + because);
    }
}
