namespace TaskPilot.Domain.Tasks.Queries;

/// <summary>
/// The Queued or Running agent run of a board card (3.6 R11; at most one per task, ADR 0044). Kind and status are the names of the
/// Agents enums: the Tasks module does not reference the Agents module (dependency convention). <paramref name="NextStage"/> (the
/// <c>PipelineStage</c> name, null for Analyst runs) and <paramref name="ReviewCycles"/> feed the pipeline chip (3.8, C20, C26).
/// </summary>
public sealed record BoardActiveRunReadModel(Guid Id, string Kind, string Status, string? NextStage = null, int ReviewCycles = 0);
