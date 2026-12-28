using System.Collections;
using System.Reflection;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Activity;

namespace TaskPilot.Api.Tests.Infrastructure.Deliveries;

/// <summary>The committed rows of deliveries, projects and activity, with a version per row like PostgreSQL's xmin.</summary>
internal sealed class DeliveryMemory
{
    private readonly Dictionary<object, (object Row, int Version)> _rows = [];

    public List<ActivityEntry> Activity { get; } = [];

    public IEnumerable<AgentDelivery> Deliveries => _rows.Values.Select(r => r.Row).OfType<AgentDelivery>().Select(Copy);

    public int Saves { get; private set; }

    /// <summary>Runs once, at the start of the next save: what another process commits at that moment.</summary>
    public Func<Task>? BeforeNextSave { get; set; }

    public void Put<T>(T row)
        where T : class => _rows[Key(row)] = (Copy(row), _rows.TryGetValue(Key(row), out var old) ? old.Version + 1 : 1);

    public (T Row, int Version)? Read<T>(object id)
        where T : class => _rows.TryGetValue(id, out var found) ? (Copy((T)found.Row), found.Version) : null;

    public IReadOnlyList<T> All<T>() => [.. _rows.Values.Select(r => r.Row).OfType<T>()];

    /// <summary>All or nothing: false when a row has another version than the one that was loaded.</summary>
    public bool Commit(IReadOnlyCollection<(object Row, int Version)> writes, IReadOnlyCollection<ActivityEntry> activity)
    {
        lock (_rows)
        {
            if (writes.Any(w => (_rows.TryGetValue(Key(w.Row), out var stored) ? stored.Version : 0) != w.Version))
            {
                return false;
            }

            foreach (var (row, version) in writes)
            {
                _rows[Key(row)] = (Copy(row), version + 1);
            }

            Activity.AddRange(activity);
            Saves++;
            return true;
        }
    }

    private static object Key(object row) => row.GetType().GetProperty("Id")!.GetValue(row)!;

    // Entities and lists are copied, values are immutable. The copy has no pending events, like a row that was read.
    private static T Copy<T>(T source)
        where T : class
    {
        var copy = (T)typeof(object).GetMethod(nameof(MemberwiseClone), BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(source, null)!;
        for (var type = copy.GetType(); type is not null && type != typeof(object); type = type.BaseType)
        {
            foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
            {
                var value = field.GetValue(copy);
                if (value is IList list)
                {
                    var items = (IList)Activator.CreateInstance(value.GetType())!;
                    foreach (var item in list)
                    {
                        if (item is not IDomainEvent)
                        {
                            items.Add(item);
                        }
                    }

                    field.SetValue(copy, items);
                }
                else if (value is RepositoryLink link)
                {
                    field.SetValue(copy, Copy(link));
                }
            }
        }

        return copy;
    }
}

/// <summary>
/// One scope over <see cref="DeliveryMemory"/>, with the behaviour of <c>EfUnitOfWork</c> that the flow depends on: a second read answers
/// the tracked instance, handlers run before the commit, a stale version refuses the whole save.
/// </summary>
internal sealed class DeliverySession(DeliveryMemory memory, IDomainEventDispatcher events)
    : IOptimisticUnitOfWork, IAgentDeliveryRepository, IProjectRepository, IActivityEntryRepository
{
    private readonly Dictionary<object, (object Row, int Version)> _tracked = [];
    private readonly HashSet<object> _changed = new(ReferenceEqualityComparer.Instance);
    private readonly List<ActivityEntry> _activity = [];

    public async Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) =>
        (await SaveCheckedAsync(cancellationToken)).IsSuccess ? 1 : throw new InvalidOperationException("Lost race.");

    public Task<Result> SaveChangesAsync<TId>(
        AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull => SaveCheckedAsync(cancellationToken);

    public async Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        await events.DispatchAsync(
            [.. _tracked.Values.Select(t => t.Row).OfType<AgentDelivery>().SelectMany(d => d.DomainEvents)], cancellationToken);
        if (memory.BeforeNextSave is { } before)
        {
            memory.BeforeNextSave = null;
            await before();
        }

        var writes = _tracked.Values.Where(t => _changed.Contains(t.Row)).ToList();
        if (!memory.Commit(writes, _activity))
        {
            return Result.Failure(ConcurrencyErrors.PreconditionFailed);
        }

        foreach (var (row, version) in writes)
        {
            _tracked[row is AgentDelivery d ? d.Id : ((Project)row).Id] = (row, version + 1);
            (row as AgentDelivery)?.ClearDomainEvents();
        }

        _changed.Clear();
        _activity.Clear();
        return Result.Success();
    }

    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull => _tracked[aggregate.Id].Version;

    public void DiscardChanges()
    {
        _tracked.Clear();
        _changed.Clear();
        _activity.Clear();
    }

    public Task<AgentDelivery?> GetByIdAsync(AgentDeliveryId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Load<AgentDelivery>(id));

    public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Load<Project>(id));

    public Task AddAsync(AgentDelivery delivery, CancellationToken cancellationToken = default)
    {
        _tracked.Add(delivery.Id, (delivery, 0));
        _changed.Add(delivery);
        return Task.CompletedTask;
    }

    public Task AddAsync(ActivityEntry entry, CancellationToken cancellationToken = default)
    {
        _activity.Add(entry);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(AgentDelivery delivery, CancellationToken cancellationToken = default) => Change(delivery, delivery.Id);

    public Task UpdateAsync(Project project, CancellationToken cancellationToken = default) => Change(project, project.Id);

    public Task<AgentDelivery?> GetByRunAsync(AgentRunId runId, CancellationToken cancellationToken = default) =>
        Task.FromResult(memory.All<AgentDelivery>().FirstOrDefault(d => d.AgentRunId == runId) is { } d ? Load<AgentDelivery>(d.Id) : null);

    public Task<IReadOnlyList<AgentDelivery>> GetStaleAsync(DateTimeOffset changedBefore, int max, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<AgentDelivery>>(
            [.. memory.Deliveries.Where(AgentDeliveryStaleness.Predicate(changedBefore).Compile()).OrderBy(d => d.UpdatedAt).Take(max)]);

    public Task<IReadOnlyList<AgentDelivery>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<AgentDelivery?> GetLatestByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<AgentDelivery?> GetLatestPushAsync(
        RepositoryLinkId repositoryLinkId, BranchName branch, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task AddAsync(Project project, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(
        IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<IReadOnlyList<ActivityEntry>> GetByTaskAsync(
        TaskItemId taskItemId, int skip = 0, int take = 50, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    private T? Load<T>(object id)
        where T : class
    {
        if (_tracked.TryGetValue(id, out var tracked))
        {
            return (T)tracked.Row;
        }

        if (memory.Read<T>(id) is not { } read)
        {
            return null;
        }

        _tracked.Add(id, (read.Row, read.Version));
        return read.Row;
    }

    private Task Change(object row, object id)
    {
        if (!_tracked.TryGetValue(id, out var tracked) || !ReferenceEquals(tracked.Row, row))
        {
            throw new InvalidOperationException("The row is not tracked by this scope.");
        }

        _changed.Add(row);
        return Task.CompletedTask;
    }
}
