using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Providers;

internal sealed class FakeAiProviderRepository : IAiProviderConfigRepository
{
    public AiProviderConfig? Stored { get; set; }

    public int Adds { get; private set; }

    public int Updates { get; private set; }

    public Task<AiProviderConfig?> GetAsync(CancellationToken cancellationToken = default) => Task.FromResult(Stored);

    public Task AddAsync(AiProviderConfig config, CancellationToken cancellationToken = default)
    {
        Adds++;
        Stored = config;
        return Task.CompletedTask;
    }

    public Task UpdateAsync(AiProviderConfig config, CancellationToken cancellationToken = default)
    {
        Updates++;
        return Task.CompletedTask;
    }
}

internal sealed class FakeOptimisticUnitOfWork : IOptimisticUnitOfWork
{
    /// <summary>Errors the next checked saves answer with (one per call), then success.</summary>
    public Queue<DomainError> SaveFailures { get; } = new();

    public int Saves { get; private set; }

    public int Discards { get; private set; }

    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull => 1;

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default) => Task.FromResult(1);

    public Task<Result> SaveChangesAsync<TId>(AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull => SaveCheckedAsync(cancellationToken);

    public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.FromResult(SaveFailures.TryDequeue(out var error) ? Result.Failure(error) : Result.Success());
    }

    public void DiscardChanges() => Discards++;
}

/// <summary>Reversible "protection" that makes it visible what reached the domain: <c>enc(&lt;plaintext&gt;)</c>.</summary>
internal sealed class FakeSecretProtector : ISecretProtector
{
    public List<string> Protected { get; } = [];

    public DomainError? Fail { get; set; }

    public Result<EncryptedSecret> Protect(string plaintext)
    {
        Protected.Add(plaintext);
        return Fail is { } error ? Result.Failure<EncryptedSecret>(error) : EncryptedSecret.Create($"enc({plaintext})");
    }

    public Result<string> Unprotect(EncryptedSecret secret) => Result.Success(secret.Ciphertext);
}

internal sealed class FakeLlmClientFactory(ILlmClient client) : ILlmClientFactory
{
    public List<AiProviderConfig> Created { get; } = [];

    public ILlmClient Create(AiProviderConfig configuration)
    {
        Created.Add(configuration);
        return client;
    }
}

/// <summary>A client whose answer and side effects the test scripts. Only <see cref="ConnectionProbeOutput"/> is supported.</summary>
internal sealed class FakeLlmClient : ILlmClient
{
    public Func<LlmRequest, CancellationToken, Task<LlmResult<ConnectionProbeOutput>>> Handler { get; set; } =
        (_, _) => Task.FromResult(Success(true));

    public List<LlmRequest> Requests { get; } = [];

    public static LlmResult<ConnectionProbeOutput> Success(bool ok) =>
        LlmResult.Success(new LlmCompletion<ConnectionProbeOutput>(
            new ConnectionProbeOutput(ok), $"{{\"ok\":{(ok ? "true" : "false")}}}", TokenUsage.Zero, "server-model"));

    public async Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken)
    {
        Requests.Add(request);
        return (LlmResult<T>)(object)await Handler(request, cancellationToken);
    }
}

internal sealed class FakeRuntimeInfo : IAiProviderRuntimeInfo
{
    public Task<string?> DescribeAsync(ProviderKind kind, CancellationToken ct) =>
        Task.FromResult(kind == ProviderKind.ClaudeCodeCli ? "Claude Code CLI 2.1.339" : null);
}

/// <summary>A clock whose timestamp only moves when the test says so, so a measured latency is exact.</summary>
internal sealed class ManualClock : TimeProvider
{
    private long _ticks;

    public override long TimestampFrequency => 1000;

    public override long GetTimestamp() => _ticks;

    public void AdvanceMilliseconds(long milliseconds) => _ticks += milliseconds;
}
