namespace TaskPilot.Domain.Agents.Runtime;

/// <summary>
/// What <see cref="StructuredCallHelper"/> needs from the execution it belongs to (ADR 0118): the run clock, the commit of the
/// run's usage after each attempt, the cancellation check between calls and the backoff delay (through <c>TimeProvider</c> in
/// the Worker, recorded and instant in tests).
/// </summary>
public sealed record StructuredCallHooks(
    Func<DateTimeOffset> Now,
    Func<CancellationToken, Task> CommitRun,
    Func<CancellationToken, Task> BeforeCall,
    Func<TimeSpan, CancellationToken, Task> Delay);
