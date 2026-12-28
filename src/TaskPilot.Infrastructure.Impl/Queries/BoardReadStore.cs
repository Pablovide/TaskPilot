using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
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
            .VisibleTo(db, userId, isAdmin)
            .Where(p => p.Id == pid)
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
                              BlockedByAgent = (bool?)task.Blocked!.SetByAgent,
                              task.UpdatedAt,
                              task.Position,
                              // DECISION: expose the shadow version (xmin) as the numeric contract version.
                              Version = EF.Property<uint>(task, "Version"),
                              CommentCount = task.Comments.Count,
                              AttachmentCount = task.Attachments.Count
                          }).ToListAsync(cancellationToken);
        rows = rows.OrderBy(r => r.Status).ThenBy(r => r.Position).ThenBy(r => r.Number).ToList();

        // A6, C9: one query for every link between two tasks of this board (never one per card), counted in memory. A link counts on
        // both of its ends; blockedByOpen counts the incoming Blocks links whose source is not Done.
        var onBoard = rows.Select(r => r.Id).ToHashSet();
        var boardLinks = await (from link in db.Set<TaskLink>().AsNoTracking()
                                join source in db.Set<TaskItem>().AsNoTracking() on EF.Property<TaskItemId>(link, "SourceTaskId") equals source.Id
                                where source.ProjectId == pid
                                select new { SourceId = source.Id, link.TargetTaskId, link.LinkType, SourceStatus = source.Status })
            .ToListAsync(cancellationToken);
        boardLinks = boardLinks.Where(l => onBoard.Contains(l.TargetTaskId)).ToList();
        var linkCounts = boardLinks.Select(l => l.SourceId).Concat(boardLinks.Select(l => l.TargetTaskId))
            .GroupBy(taskId => taskId).ToDictionary(g => g.Key, g => g.Count());
        var blockedByOpen = boardLinks.Where(l => l.LinkType == LinkType.Blocks && l.SourceStatus != TaskStatus.Done)
            .GroupBy(l => l.TargetTaskId).ToDictionary(g => g.Key, g => g.Count());

        // 3.6 R11: one query for the active (Queued or Running) runs of the board's tasks, for the card chip.
        var taskIds = rows.Select(r => r.Id).ToList();
        var activeRuns = (await db.Set<AgentRun>().AsNoTracking()
                .Where(run => (run.Status == AgentRunStatus.Queued || run.Status == AgentRunStatus.Running) && taskIds.Contains(run.TaskItemId))
                .Select(run => new { run.TaskItemId, Id = run.Id.Value, run.Kind, run.Status, run.QueuedAt, run.NextStage, run.ReviewCycles })
                .ToListAsync(cancellationToken))
            .GroupBy(run => run.TaskItemId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(run => run.QueuedAt).Select(run => new BoardActiveRunReadModel(
                run.Id, run.Kind.ToString(), run.Status.ToString(), run.NextStage?.ToString(), run.ReviewCycles)).First());

        // G7: one query for the deliveries of the board's tasks; the newest one of each task goes on its card.
        var deliveries = (await db.Set<AgentDelivery>().AsNoTracking()
                .Where(delivery => delivery.ProjectId == pid)
                .OrderByDescending(delivery => delivery.CreatedAt)
                .ThenByDescending(delivery => delivery.Id)
                .Select(delivery => new { delivery.TaskItemId, delivery.Status, delivery.PullRequestNumber, delivery.PullRequestUrl })
                .ToListAsync(cancellationToken))
            .DistinctBy(delivery => delivery.TaskItemId)
            .ToDictionary(delivery => delivery.TaskItemId, delivery => new BoardDeliveryReadModel(
                delivery.Status.ToString(), delivery.PullRequestNumber, delivery.PullRequestUrl));

        var assigneeIds = rows.Where(r => r.AssigneeUserId is not null).Select(r => r.AssigneeUserId!.Value.Value).Distinct().ToList();
        var names = (await db.Set<User>().AsNoTracking().Select(u => new { Id = u.Id.Value, Name = u.DisplayName.Value })
            .ToListAsync(cancellationToken)).Where(u => assigneeIds.Contains(u.Id)).ToDictionary(u => u.Id, u => u.Name);

        var columns = new[] { TaskStatus.Backlog, TaskStatus.ToDo, TaskStatus.Doing, TaskStatus.Review, TaskStatus.Done }
            .Select(status => new BoardColumnReadModel(status, rows.Where(row => row.Status == status)
                .Select(row => new TaskCardReadModel(row.Id.Value, $"{project.Key}-{row.Number}", row.Number, row.Title, row.Score,
                    row.AssigneeKind, row.AssigneeUserId?.Value, row.AssigneeKind == ActorKind.Agent ? "AI Agent" : row.AssigneeUserId is null ? null : names.GetValueOrDefault(row.AssigneeUserId.Value.Value), row.ReporterKind, row.ReporterUserId?.Value, row.Status,
                    row.IsBlocked, row.BlockedReason, row.BlockedAt, row.UpdatedAt, row.Position,
                    row.Version, row.CommentCount, row.AttachmentCount,
                    linkCounts.GetValueOrDefault(row.Id), blockedByOpen.GetValueOrDefault(row.Id), activeRuns.GetValueOrDefault(row.Id), row.BlockedByAgent ?? false,
                    deliveries.GetValueOrDefault(row.Id))).ToList()))
            .ToList();
        return new BoardReadModel(project.Id, project.Name, project.Key, columns);
    }
}
