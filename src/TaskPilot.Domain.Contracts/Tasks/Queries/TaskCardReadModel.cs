using TaskPilot.Domain.Common.ValueObjects;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record TaskCardReadModel(Guid Id, string Key, int Number, string Title, int? Score, ActorKind? AssigneeKind,
    Guid? AssigneeId, string? AssigneeDisplayName, ActorKind ReporterKind, Guid? ReporterId, TaskStatus Status,
    bool IsBlocked, string? BlockedReason, DateTimeOffset? BlockedAt, DateTimeOffset UpdatedAt, decimal Position, long Version,
    int CommentCount, int AttachmentCount, int LinkCount = 0, int BlockedByOpen = 0, BoardActiveRunReadModel? ActiveRun = null, bool BlockedByAgent = false,
    BoardDeliveryReadModel? Delivery = null);
