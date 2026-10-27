using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Infrastructure.Queries;

internal sealed class BoardReadStore(TaskPilotDbContext db) : IBoardReadStore
{
    public async Task<BoardReadModel?> GetForUserAsync(Guid projectId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var project = await db.Set<Project>().AsNoTracking()
            .Where(p => p.Id.Value == projectId && (isAdmin || p.Accesses.Any(a =>
                db.Set<Team>().Any(t => t.Id == a.Id && t.Members.Any(m => m.Id.Value == userId)))))
            .Select(p => new { Id = p.Id.Value, Name = p.Name.Value, Key = p.Key.Value })
            .SingleOrDefaultAsync(cancellationToken);
        if (project is null) return null;

        var rows = await (from task in db.Set<TaskItem>().AsNoTracking()
                          where task.ProjectId.Value == projectId
                          join user in db.Set<User>().AsNoTracking() on task.Assignee!.UserId!.Value.Value equals user.Id.Value into users
                          from assigneeUser in users.DefaultIfEmpty()
                          orderby task.Status, task.Position, task.Number.Value
                          select new
                          {
                              task.Id,
                              Number = task.Number.Value,
                              task.Title,
                              Score = task.Score == null ? null : (int?)task.Score.Value.Value,
                              AssigneeKind = (ActorKind?)task.Assignee!.Kind,
                              AssigneeId = task.Assignee!.UserId!.Value.Value,
                              AssigneeName = task.Assignee!.Kind == ActorKind.Agent ? "AI Agent" : assigneeUser.DisplayName.Value,
                              ReporterKind = task.Reporter.Kind,
                              ReporterId = task.Reporter.UserId!.Value.Value,
                              task.Status,
                              IsBlocked = task.Blocked != null,
                              BlockedReason = task.Blocked!.Text,
                              BlockedAt = (DateTimeOffset?)task.Blocked!.At,
                              task.UpdatedAt,
                              task.Position,
                              // DECISION: expose the schema's shadow rowversion as the numeric contract version.
                              VersionBytes = EF.Property<byte[]>(task, "Version"),
                              CommentCount = task.Comments.Count,
                              AttachmentCount = task.Attachments.Count
                          }).ToListAsync(cancellationToken);

        var columns = new[] { TaskStatus.Backlog, TaskStatus.ToDo, TaskStatus.Doing, TaskStatus.Review, TaskStatus.Done }
            .Select(status => new BoardColumnReadModel(status, rows.Where(row => row.Status == status)
                .Select(row => new TaskCardReadModel(row.Id.Value, $"{project.Key}-{row.Number}", row.Number, row.Title, row.Score,
                    row.AssigneeKind, row.AssigneeId, row.AssigneeName, row.ReporterKind, row.ReporterId, row.Status,
                    row.IsBlocked, row.BlockedReason, row.BlockedAt, row.UpdatedAt, row.Position,
                    BitConverter.ToInt64(row.VersionBytes), row.CommentCount, row.AttachmentCount)).ToList()))
            .ToList();
        return new BoardReadModel(project.Id, project.Name, project.Key, columns);
    }
}
