using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.Queries;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Infrastructure.Queries;

internal sealed class TaskReadStore(TaskPilotDbContext db) : ITaskReadStore
{
    private const string AgentName = "AI Agent";
    private const string UnknownName = "Unknown user";

    public async Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var id = new TaskItemId(taskId);
        var row = await (from task in VisibleTasks(userId, isAdmin)
                         where task.Id == id
                         join project in db.Set<Project>().AsNoTracking() on task.ProjectId equals project.Id
                         select new
                         {
                             TaskId = task.Id,
                             ProjectId = project.Id,
                             ProjectName = project.Name.Value,
                             ProjectKey = project.Key.Value,
                             Number = task.Number.Value,
                             task.Title,
                             task.Description,
                             task.Status,
                             task.Position,
                             Version = EF.Property<uint>(task, "Version"),
                             ReporterKind = task.Reporter.Kind,
                             ReporterUserId = task.Reporter.UserId,
                             AssigneeKind = (ActorKind?)task.Assignee!.Kind,
                             AssigneeUserId = task.Assignee!.UserId,
                             Score = task.Score == null ? null : (int?)task.Score.Value.Value,
                             WorkingBranch = task.WorkingBranch == null ? null : task.WorkingBranch.Value,
                             IsBlocked = task.Blocked != null,
                             BlockedReason = task.Blocked!.Text,
                             BlockedAt = (DateTimeOffset?)task.Blocked!.At,
                             BlockedByAgent = (bool?)task.Blocked!.SetByAgent,
                             task.ReportedAt,
                             task.UpdatedAt,
                             task.ResolvedAt,
                         }).SingleOrDefaultAsync(cancellationToken);
        if (row is null) return null;

        // C9, A6: both directions come from one join each (target / source task), restricted to the task's own project, so a link
        // that points outside the project (impossible through AddLink) never shows another project's key or title.
        var outgoing = await (from link in db.Set<TaskLink>().AsNoTracking()
                              where EF.Property<TaskItemId>(link, "SourceTaskId") == id
                              join target in db.Set<TaskItem>().AsNoTracking() on link.TargetTaskId equals target.Id
                              where target.ProjectId == row.ProjectId
                              select new { link.Id, TargetId = target.Id, link.LinkType, Number = target.Number.Value, target.Title, target.Status })
            .ToListAsync(cancellationToken);
        // DECISION (lead fix, task 3.4 phase 5): ordered after materialisation: EF cannot translate an ORDER BY on the TaskNumber
        // value object's member (GetTask answered 500 for every task); a task has few links, so sorting in memory is free.
        var links = outgoing.OrderBy(l => l.Number).ThenBy(l => l.LinkType).Select(l => new TaskLinkReadModel(
            l.Id.Value, l.TargetId.Value, l.LinkType, $"{row.ProjectKey}-{l.Number}", l.Title, l.Status)).ToList();
        var incoming = await (from link in db.Set<TaskLink>().AsNoTracking()
                              where link.TargetTaskId == id
                              join source in db.Set<TaskItem>().AsNoTracking() on EF.Property<TaskItemId>(link, "SourceTaskId") equals source.Id
                              where source.ProjectId == row.ProjectId
                              select new { link.Id, SourceId = source.Id, link.LinkType, Number = source.Number.Value, source.Title, source.Status })
            .ToListAsync(cancellationToken);
        var linkedFrom = incoming.OrderBy(l => l.Number).ThenBy(l => l.LinkType).Select(l => new IncomingTaskLinkReadModel(
            l.Id.Value, l.SourceId.Value, $"{row.ProjectKey}-{l.Number}", l.Title, l.Status, l.LinkType)).ToList();
        var reassignments = await db.Set<Reassignment>().AsNoTracking()
            .Where(r => EF.Property<TaskItemId>(r, "TaskItemId") == id)
            .OrderBy(r => r.At)
            .Select(r => new
            {
                r.Id,
                FromKind = r.From.Kind,
                FromUserId = r.From.UserId,
                ToKind = r.To.Kind,
                ToUserId = r.To.UserId,
                r.ContextNote,
                r.Instruction,
                Branch = r.Branch.Value,
                ByKind = r.By.Kind,
                ByUserId = r.By.UserId,
                r.At,
            }).ToListAsync(cancellationToken);

        var names = await NamesAsync([row.ReporterUserId, row.AssigneeUserId], cancellationToken);
        return new TaskDetailReadModel(row.TaskId.Value, row.ProjectId.Value, row.ProjectName, row.ProjectKey,
            $"{row.ProjectKey}-{row.Number}", row.Number, row.Title, row.Description, row.Status, row.Position,
            // DECISION: expose the shadow version (xmin) as the numeric contract version, as the board does.
            row.Version,
            row.ReporterKind, row.ReporterUserId?.Value, DisplayName(row.ReporterKind, row.ReporterUserId, names),
            row.AssigneeKind, row.AssigneeUserId?.Value,
            row.AssigneeKind is null ? null : DisplayName(row.AssigneeKind.Value, row.AssigneeUserId, names),
            row.Score, row.WorkingBranch, row.IsBlocked, row.BlockedReason, row.BlockedAt, row.ReportedAt, row.UpdatedAt,
            row.ResolvedAt, links,
            reassignments.Select(r => new ReassignmentReadModel(r.Id.Value, r.FromKind, r.FromUserId?.Value, r.ToKind,
                r.ToUserId?.Value, r.ContextNote, r.Instruction, r.Branch, r.ByKind, r.ByUserId?.Value, r.At)).ToList(),
            linkedFrom, row.BlockedByAgent ?? false);
    }

    public async Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(Guid taskId, Guid userId, bool isAdmin, int skip, int take,
        CancellationToken cancellationToken)
    {
        var id = new TaskItemId(taskId);
        if (!await VisibleTasks(userId, isAdmin).AnyAsync(t => t.Id == id, cancellationToken)) return null;

        var rows = await db.Set<Comment>().AsNoTracking()
            .Where(c => EF.Property<TaskItemId>(c, "TaskItemId") == id)
            .OrderBy(c => c.CreatedAt).ThenBy(c => c.Id)
            .Skip(skip).Take(take)
            .Select(c => new { c.Id, c.Author.Kind, c.Author.UserId, c.Body, c.CreatedAt, c.EditedAt, c.ReplyTo })
            .ToListAsync(cancellationToken);
        var names = await NamesAsync(rows.Select(r => r.UserId), cancellationToken);
        return rows.Select(r => new CommentReadModel(r.Id.Value, taskId, r.Kind, r.UserId?.Value,
            DisplayName(r.Kind, r.UserId, names), r.Body, r.CreatedAt, r.EditedAt, r.ReplyTo?.Value)).ToList();
    }

    public async Task<CommentReadModel?> GetCommentAsync(Guid taskId, Guid commentId, Guid userId, bool isAdmin,
        CancellationToken cancellationToken)
    {
        var id = new TaskItemId(taskId);
        var wanted = new CommentId(commentId);
        if (!await VisibleTasks(userId, isAdmin).AnyAsync(t => t.Id == id, cancellationToken)) return null;

        var row = await db.Set<Comment>().AsNoTracking()
            .Where(c => EF.Property<TaskItemId>(c, "TaskItemId") == id && c.Id == wanted)
            .Select(c => new { c.Id, c.Author.Kind, c.Author.UserId, c.Body, c.CreatedAt, c.EditedAt, c.ReplyTo })
            .SingleOrDefaultAsync(cancellationToken);
        if (row is null) return null;

        var names = await NamesAsync([row.UserId], cancellationToken);
        return new CommentReadModel(row.Id.Value, taskId, row.Kind, row.UserId?.Value,
            DisplayName(row.Kind, row.UserId, names), row.Body, row.CreatedAt, row.EditedAt, row.ReplyTo?.Value);
    }

    public async Task<IReadOnlyList<AttachmentReadModel>?> ListAttachmentsAsync(Guid taskId, Guid userId, bool isAdmin,
        CancellationToken cancellationToken)
    {
        var id = new TaskItemId(taskId);
        if (!await VisibleTasks(userId, isAdmin).AnyAsync(t => t.Id == id, cancellationToken)) return null;

        return await AttachmentRowsAsync(id, null, cancellationToken);
    }

    public async Task<AttachmentReadModel?> GetAttachmentAsync(Guid taskId, Guid attachmentId, Guid userId, bool isAdmin,
        CancellationToken cancellationToken)
    {
        var id = new TaskItemId(taskId);
        if (!await VisibleTasks(userId, isAdmin).AnyAsync(t => t.Id == id, cancellationToken)) return null;

        return (await AttachmentRowsAsync(id, new AttachmentId(attachmentId), cancellationToken)).SingleOrDefault();
    }

    // Oldest first (ties by id), the uploader's display name resolved like the comment author's.
    private async Task<IReadOnlyList<AttachmentReadModel>> AttachmentRowsAsync(
        TaskItemId taskId, AttachmentId? only, CancellationToken cancellationToken)
    {
        var query = db.Set<Attachment>().AsNoTracking().Where(a => EF.Property<TaskItemId>(a, "TaskItemId") == taskId);
        if (only is { } wanted)
        {
            query = query.Where(a => a.Id == wanted);
        }

        var rows = await query.OrderBy(a => a.UploadedAt).ThenBy(a => a.Id)
            .Select(a => new { a.Id, a.FileName, a.ContentType, a.SizeBytes, a.UploadedBy, a.UploadedAt })
            .ToListAsync(cancellationToken);
        var names = await NamesAsync(rows.Select(r => (UserId?)r.UploadedBy), cancellationToken);
        return rows.Select(r => new AttachmentReadModel(r.Id.Value, taskId.Value, r.FileName, r.ContentType, r.SizeBytes,
            r.UploadedBy.Value, DisplayName(ActorKind.Human, r.UploadedBy, names), r.UploadedAt)).ToList();
    }

    public async Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(Guid taskId, Guid userId, bool isAdmin, int skip,
        int take, CancellationToken cancellationToken)
    {
        var id = new TaskItemId(taskId);
        if (!await VisibleTasks(userId, isAdmin).AnyAsync(t => t.Id == id, cancellationToken)) return null;

        var rows = await db.Set<ActivityEntry>().AsNoTracking()
            .Where(a => a.TaskItemId == id)
            // One move can write several entries at the same instant; the type gives them a fixed order (ADR 0161).
            .OrderByDescending(a => a.OccurredAt).ThenByDescending(a => a.Type).ThenByDescending(a => a.Id)
            .Skip(skip).Take(take)
            .Select(a => new
            {
                a.Id,
                a.Actor.Kind,
                a.Actor.UserId,
                a.Type,
                a.Data,
                TokensIn = a.TokenUsage == null ? null : (long?)a.TokenUsage.Input,
                TokensOut = a.TokenUsage == null ? null : (long?)a.TokenUsage.Output,
                a.OccurredAt,
                a.Model,
                a.EstimatedCostUsd,
            }).ToListAsync(cancellationToken);
        var names = await NamesAsync(rows.Select(r => r.UserId), cancellationToken);
        return rows.Select(r => new ActivityEntryReadModel(r.Id.Value, taskId, r.Kind, r.UserId?.Value,
            DisplayName(r.Kind, r.UserId, names), r.Type, r.Data, r.TokensIn, r.TokensOut, r.OccurredAt, r.Model, r.EstimatedCostUsd)).ToList();
    }

    private IQueryable<TaskItem> VisibleTasks(Guid userId, bool isAdmin)
    {
        var visibleProjects = db.Set<Project>().AsNoTracking().VisibleTo(db, userId, isAdmin);
        return db.Set<TaskItem>().AsNoTracking().Where(t => visibleProjects.Any(p => p.Id == t.ProjectId));
    }

    // EF cannot translate a join through the nested value-object id, so names are resolved here as BoardReadStore does.
    private async Task<Dictionary<Guid, string>> NamesAsync(IEnumerable<UserId?> ids, CancellationToken cancellationToken)
    {
        var wanted = ids.Where(i => i is not null).Select(i => i!.Value.Value).ToHashSet();
        if (wanted.Count == 0) return [];
        return (await db.Set<User>().AsNoTracking().Select(u => new { Id = u.Id.Value, Name = u.DisplayName.Value })
            .ToListAsync(cancellationToken)).Where(u => wanted.Contains(u.Id)).ToDictionary(u => u.Id, u => u.Name);
    }

    private static string DisplayName(ActorKind kind, UserId? userId, Dictionary<Guid, string> names) =>
        kind == ActorKind.Agent ? AgentName : userId is not null && names.TryGetValue(userId.Value.Value, out var name) ? name : UnknownName;
}
