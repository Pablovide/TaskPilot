namespace TaskPilot.Infrastructure.Processes;

/// <summary>How a process ended. The output may echo a secret, so this is not a record: no generated <c>ToString</c> prints it.</summary>
public sealed class ProcessRunResult
{
    public required int ExitCode { get; init; }

    public required string StandardOutput { get; init; }

    public required string StandardError { get; init; }

    public required TimeSpan Duration { get; init; }

    public bool TimedOut { get; init; }

    public bool OutputLimitExceeded { get; init; }

    /// <summary>The executable was missing or could not be executed.</summary>
    public bool StartFailed { get; init; }
}
