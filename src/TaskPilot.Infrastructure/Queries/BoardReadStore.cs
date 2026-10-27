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
        var pid = new TaskPilot.Domain.Common.Ids.ProjectId(projectId);
        var project = await db.Set<Project>().AsNoTracking()
            .Where(p => p.Id == pid && (isAdmin || p.Accesses.Any(a =>
                db.Set<Team>().Any(t => t.Id == a.Id && t.Members.Any(m => m.Id.Value == userId)))))
            .Select(p => new { Id = p.Id.Value, Name = p.Name.Value, Key = p.Key.Value })
            .SingleOrDefaultAsync(cancellationToken);
        if (project is null) return null;

        var rows = await (from task in db.Set<TaskItem>().AsNoTracking()
                          where task.ProjectId == pid
                          select new
                          {
                              task.Id,
                              Number = task.Number.Value,
                              task.Title,
                              Score = task.Score == null ? null : (int?)task.Score.Value.Value,
                              AssigneeKind = (ActorKind?)task.Assignee!.Kind,
                              AssigneeUserId = task.Assignee!.UserId,
                              ReporterKind = task.Reporter.Kind,
                              ReporterUserId = task.Reporter.UserId,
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
        rows = rows.OrderBy(r => r.Status).ThenBy(r => r.Position).ThenBy(r => r.Number).ToList();

        var assigneeIds = rows.Where(r => r.AssigneeUserId is not null).Select(r => r.AssigneeUserId!.Value.Value).Distinct().ToList();
        var names = (await db.Set<User>().AsNoTracking().Select(u => new { Id = u.Id.Value, Name = u.DisplayName.Value })
            .ToListAsync(cancellationToken)).Where(u => assigneeIds.Contains(u.Id)).ToDictionary(u => u.Id, u => u.Name);

        var columns = new[] { TaskStatus.Backlog, TaskStatus.ToDo, TaskStatus.Doing, TaskStatus.Review, TaskStatus.Done }
            .Select(status => new BoardColumnReadModel(status, rows.Where(row => row.Status == status)
                .Select(row => new TaskCardReadModel(row.Id.Value, $"{project.Key}-{row.Number}", row.Number, row.Title, row.Score,
                    row.AssigneeKind, row.AssigneeUserId?.Value, row.AssigneeKind == ActorKind.Agent ? "AI Agent" : row.AssigneeUserId is null ? null : names.GetValueOrDefault(row.AssigneeUserId.Value.Value), row.ReporterKind, row.ReporterUserId?.Value, row.Status,
                    row.IsBlocked, row.BlockedReason, row.BlockedAt, row.UpdatedAt, row.Position,
                    BitConverter.ToInt64(row.VersionBytes), row.CommentCount, row.AttachmentCount)).ToList()))
            .ToList();
        return new BoardReadModel(project.Id, project.Name, project.Key, columns);
    }
}
