using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Api.Contracts.Tasks;

public static class TaskDetailMappings
{
    public static TaskDto ToTaskDto(this TaskDetailReadModel task) => new(
        task.Id,
        task.ProjectId,
        task.Key,
        task.Number,
        task.Title,
        task.Description,
        task.Status,
        (double)task.Position,
        new ActorDto(task.ReporterKind, task.ReporterId),
        task.AssigneeKind is null ? null : new ActorDto(task.AssigneeKind.Value, task.AssigneeId),
        task.Score,
        task.WorkingBranch,
        task.IsBlocked ? new BlockInfo(task.BlockedReason ?? string.Empty, task.BlockedAt ?? task.UpdatedAt, task.BlockedByAgent) : null,
        task.ReportedAt,
        task.UpdatedAt,
        task.ResolvedAt,
        task.Links.Select(ToTaskLinkDto).ToList(),
        (task.LinkedFrom ?? []).Select(link => new IncomingTaskLinkDto(
            link.Id, link.SourceTaskId, link.SourceKey, link.SourceTitle, link.SourceStatus, link.LinkType)).ToList(),
        task.Reassignments.Select(r => new ReassignmentDto(r.Id, new ActorDto(r.FromKind, r.FromId), new ActorDto(r.ToKind, r.ToId),
            r.ContextNote, r.Instruction, r.Branch, new ActorDto(r.ByKind, r.ById), r.At)).ToList(),
        task.ProjectName,
        task.ProjectKey,
        task.ReporterDisplayName,
        task.AssigneeDisplayName);

    public static TaskLinkDto ToTaskLinkDto(this TaskLinkReadModel link) => new(
        link.Id, link.TargetTaskId, link.LinkType, link.TargetKey, link.TargetTitle, link.TargetStatus);

    public static AttachmentDto ToAttachmentDto(this AttachmentReadModel attachment) => new(
        attachment.Id,
        attachment.TaskId,
        attachment.FileName,
        attachment.ContentType,
        attachment.SizeBytes,
        attachment.UploadedBy,
        attachment.UploadedAt,
        attachment.UploaderDisplayName);

    public static CommentDto ToCommentDto(this CommentReadModel comment) => new(
        comment.Id,
        comment.TaskId,
        new ActorDto(comment.AuthorKind, comment.AuthorId),
        comment.Body,
        comment.CreatedAt,
        comment.EditedAt,
        comment.ReplyTo,
        comment.AuthorDisplayName);

    public static ActivityEntryDto ToActivityEntryDto(this ActivityEntryReadModel entry) => new(
        entry.Id,
        entry.TaskId,
        new ActorDto(entry.ActorKind, entry.ActorId),
        entry.Type,
        entry.Data,
        entry.TokensIn is null || entry.TokensOut is null
            ? null
            : new TokenUsageDto(entry.TokensIn.Value, entry.TokensOut.Value, entry.TokensIn.Value + entry.TokensOut.Value),
        entry.OccurredAt,
        entry.ActorDisplayName,
        entry.Model,
        entry.EstimatedCostUsd);
}
