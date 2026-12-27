using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>The output of one stage (C20): exactly one member is set, the one of the stage. Model output, shown as data.</summary>
public sealed record AgentRunStageDetailDto(
    PlannerStageDetailDto? Planner = null,
    ArchitectStageDetailDto? Architect = null,
    ImplementerStageDetailDto? Implementer = null,
    ReviewerStageDetailDto? Reviewer = null,
    TesterStageDetailDto? Tester = null);

public sealed record PlannerStageDetailDto(
    string Plan,
    IReadOnlyList<string> Steps,
    IReadOnlyList<string> FilesToRead,
    IReadOnlyList<string> FilesToChange,
    string? MissingContext);

/// <summary>The architect's design notes (Full profile, ADR 0162).</summary>
public sealed record ArchitectStageDetailDto(string DesignNotes);

/// <summary>The implementer's notes and the paths and kinds of its edits; never the search, replace or content texts.</summary>
public sealed record ImplementerStageDetailDto(string Notes, IReadOnlyList<StageEditSummaryDto> Edits, string? MissingContext);

public sealed record StageEditSummaryDto(string Path, EditKind Kind);

public sealed record ReviewerStageDetailDto(
    StageOutcome Outcome,
    IReadOnlyList<ReviewFindingKind> Findings,
    string Rationale,
    IReadOnlyList<ReviewCommentDto> Comments);

/// <summary>The tester's static validation as the model wrote it (Full profile, ADR 0162): nothing was executed.</summary>
public sealed record TesterStageDetailDto(StageOutcome Outcome, string TestSummary);

public sealed record ReviewCommentDto(string? Path, string Note);
