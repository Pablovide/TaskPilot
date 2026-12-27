namespace TaskPilot.Domain.Agents.Runs;

/// <summary>
/// Which stage sequence a pipeline run walks (ADR 0123, C3). Copied into <see cref="RunLimits.Profile"/> at queue time from
/// <c>Agents__Pipeline__Profile</c>.
/// </summary>
public enum PipelineProfile
{
    /// <summary>Planner, Implementer, Reviewer (task 3.8). A reviewer bounce always goes back to the Implementer.</summary>
    Minimal = 0,

    /// <summary>
    /// Planner, Architect, Implementer, Reviewer, Tester (ADR 0162). A reviewer bounce with a Design or Pattern finding goes back to
    /// the Architect, any other bounce to the Implementer.
    /// </summary>
    Full = 1,
}
