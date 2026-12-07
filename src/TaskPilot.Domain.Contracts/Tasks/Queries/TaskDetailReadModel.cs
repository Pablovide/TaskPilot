using TaskPilot.Domain.Common.ValueObjects;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record TaskDetailReadModel(Guid Id, Guid ProjectId, string ProjectName, string ProjectKey, string Key, int Number,
    string Title, string Description, TaskStatus Status, decimal Position, long Version, ActorKind ReporterKind, Guid? ReporterId,
    string ReporterDisplayName, ActorKind? AssigneeKind, Guid? AssigneeId, string? AssigneeDisplayName, int? Score,
    string? WorkingBranch, bool IsBlocked, string? BlockedReason, DateTimeOffset? BlockedAt, DateTimeOffset ReportedAt,
    DateTimeOffset UpdatedAt, DateTimeOffset? ResolvedAt, IReadOnlyList<TaskLinkReadModel> Links,
    IReadOnlyList<ReassignmentReadModel> Reassignments,
    IReadOnlyList<IncomingTaskLinkReadModel>? LinkedFrom = null, bool BlockedByAgent = false);
