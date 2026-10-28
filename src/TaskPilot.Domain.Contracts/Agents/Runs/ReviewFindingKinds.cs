namespace TaskPilot.Domain.Agents.Runs;

/// <summary>Classification of reviewer findings, supplied by the agent so the domain never parses free text.</summary>
[Flags]
public enum ReviewFindingKinds
{
    None = 0,
    Design = 1,
    Pattern = 2,
    Other = 4,
}
