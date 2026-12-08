namespace TaskPilot.Infrastructure.Processes;

/// <summary>The only way production code runs a child process (ADR 0146).</summary>
public interface IProcessRunner
{
    /// <summary>
    /// Runs one process to its end. A non-zero exit, a timeout, too much output and a start failure are values of the result.
    /// When the caller cancels, the process tree is stopped (SIGINT, SIGTERM after 5 s, kill) and then
    /// <see cref="OperationCanceledException"/> is thrown.
    /// </summary>
    Task<ProcessRunResult> RunAsync(ProcessRunRequest request, CancellationToken cancellationToken);
}
