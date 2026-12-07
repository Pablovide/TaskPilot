namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Which stage sequence a pipeline run walks (ADR 0123, C3). Copied into <see cref="RunLimits.Profile"/> at queue time from
/// <c>Agents__Pipeline__Profile</c>.
/// </summary>
public enum PipelineProfile
{
    /// <summary>Planner, Implementer, Reviewer (task 3.8). A reviewer bounce always goes back to the Implementer.</summary>
    Minimal = 0,

    /// <summary>Planner, Architect, Implementer, Reviewer, Tester (task 9b). Rejected by <see cref="PipelineOptions.Validate"/> until then.</summary>
    Full = 1,
}
