using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Api.Contracts.Tasks;

public static class BoardMappings
{
    public static Board ToBoard(this BoardReadModel model) => new(
        model.ProjectId,
        model.Columns.Select(column => new BoardColumn(column.Status, column.Tasks.Select(ToTaskCard).ToList())).ToList(),
        model.ProjectName,
        model.ProjectKey);

    private static TaskCard ToTaskCard(TaskCardReadModel task) => new(
        task.Id,
        task.Key,
        task.Number,
        task.Title,
        task.Status,
        (double)task.Position,
        new ActorDto(task.ReporterKind, task.ReporterId),
        task.AssigneeKind is null ? null : new ActorDto(task.AssigneeKind.Value, task.AssigneeId),
        task.Score,
        task.IsBlocked ? new BlockInfo(task.BlockedReason ?? string.Empty, task.BlockedAt ?? task.UpdatedAt, task.BlockedByAgent) : null,
        task.UpdatedAt,
        task.Version,
        task.CommentCount,
        task.AttachmentCount,
        task.LinkCount,
        task.BlockedByOpen,
        task.AssigneeDisplayName,
        task.ActiveRun is null ? null : new BoardActiveRun(
            task.ActiveRun.Id,
            Enum.Parse<TaskPilot.Domain.Agents.Runs.AgentRunKind>(task.ActiveRun.Kind),
            Enum.Parse<TaskPilot.Domain.Agents.Runs.AgentRunStatus>(task.ActiveRun.Status),
            task.ActiveRun.NextStage is { } next ? Enum.Parse<TaskPilot.Domain.Agents.Runs.PipelineStage>(next) : null,
            task.ActiveRun.ReviewCycles),
        task.Delivery is null ? null : new BoardDelivery(
            Enum.Parse<TaskPilot.Domain.Agents.Deliveries.AgentDeliveryStatus>(task.Delivery.Status),
            task.Delivery.PullRequestNumber,
            task.Delivery.PullRequestUrl));
}
