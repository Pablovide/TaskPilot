namespace TaskPilot.Domain.Tasks.Queries;

/// <summary>
/// The Queued or Running agent run of a board card (3.6 R11; at most one per task, ADR 0044). Kind and status are the names of the
/// Agents enums: the Tasks module does not reference the Agents module (dependency convention).
/// </summary>
public sealed record BoardActiveRunReadModel(Guid Id, string Kind, string Status);
