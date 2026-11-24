using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>Full task. Responses carry the ETag header.</summary>
public sealed record TaskDto(
    Guid Id,
    Guid ProjectId,
    string Key,
    int Number,
    string Title,
    string Description,
    TaskStatus Status,
    double Position,
    ActorDto Reporter,
    ActorDto? Assignee,
    int? Score,
    string? WorkingBranch,
    BlockInfo? Blocked,
    DateTimeOffset ReportedAt,
    DateTimeOffset UpdatedAt,
    DateTimeOffset? ResolvedAt,
    IReadOnlyList<TaskLinkDto> Links,
    IReadOnlyList<IncomingTaskLinkDto> LinkedFrom,
    IReadOnlyList<ReassignmentDto> Reassignments,
    string ProjectName,
    string ProjectKey,
    string ReporterDisplayName,
    string? AssigneeDisplayName);
