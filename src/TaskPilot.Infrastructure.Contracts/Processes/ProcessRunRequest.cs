namespace TaskPilot.Infrastructure.Processes;

/// <summary>
/// One process to run. <see cref="Arguments"/> are passed one by one, never through a shell. <see cref="Environment"/> replaces
/// the inherited environment and may hold a credential, so this is not a record: no generated <c>ToString</c> can print it.
/// </summary>
public sealed class ProcessRunRequest
{
    public required string FileName { get; init; }

    public required IReadOnlyList<string> Arguments { get; init; }

    public required IReadOnlyDictionary<string, string> Environment { get; init; }

    public required string WorkingDirectory { get; init; }

    public required string StandardInput { get; init; }

    public required TimeSpan Timeout { get; init; }

    /// <summary>Cap on the captured output; a process that writes more is killed.</summary>
    public required int MaxOutputBytes { get; init; }
}
