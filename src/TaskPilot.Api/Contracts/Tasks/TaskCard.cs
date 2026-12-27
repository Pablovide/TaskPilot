using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>Summary projection of a task for the board.</summary>
public sealed record TaskCard(
    Guid Id,
    string Key,
    int Number,
    string Title,
    TaskStatus Status,
    double Position,
    ActorDto Reporter,
    ActorDto? Assignee,
    int? Score,
    BlockInfo? Blocked,
    DateTimeOffset UpdatedAt,
    long Version,
    int CommentCount,
    int AttachmentCount,
    int LinkCount,
    int BlockedByOpen,
    string? AssigneeDisplayName = null,
    BoardActiveRun? ActiveRun = null,
    BoardDelivery? Delivery = null);
