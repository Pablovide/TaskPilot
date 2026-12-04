namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// What <see cref="StructuredCallHelper"/> needs from the execution it belongs to (ADR 0118): the run clock, the commit of the
/// run's usage after each attempt, the cancellation check between calls and the backoff delay (through <c>TimeProvider</c> in
/// the Worker, recorded and instant in tests).
/// </summary>
/// <param name="Now">The run clock.</param>
/// <param name="CommitRun">Persists one attempt's <see cref="RunUsageCommit"/> on the run row only (review 1 R1-04: in the
/// executor a side scope of its own, so whatever the handler has staged in the shared unit of work is never committed mid-run).</param>
/// <param name="BeforeCall">The cancellation check before every model call.</param>
/// <param name="Delay">The provider backoff.</param>
public sealed record StructuredCallHooks(
    Func<DateTimeOffset> Now,
    Func<RunUsageCommit, CancellationToken, Task> CommitRun,
    Func<CancellationToken, Task> BeforeCall,
    Func<TimeSpan, CancellationToken, Task> Delay);
