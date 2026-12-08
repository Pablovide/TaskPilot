namespace TaskPilot.Api.Contracts.Agents;

/// <summary>How the analyst is queued (ADR 0138).</summary>
public enum AnalystRunMode
{
    Normal = 0,
    Retry = 1,
}

/// <summary>Optional body of QueueAnalystRun; no body means <see cref="AnalystRunMode.Normal"/>.</summary>
public sealed record QueueAnalystRunRequest
{
    public AnalystRunMode Mode { get; init; }
}
