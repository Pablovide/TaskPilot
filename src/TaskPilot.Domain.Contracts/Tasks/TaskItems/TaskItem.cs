using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed class TaskItem : AggregateRoot<TaskItemId>
{
    public const int TitleMaxLength = 200;

    // DECISION: the Description column is text; the domain caps it at 20000 characters so one write cannot
    // store an unbounded blob. Comment bodies use CommentBodyMaxLength at the API edge for the same reason.
    public const int DescriptionMaxLength = 20000;

    public const int CommentBodyMaxLength = 10000;

    private readonly List<Comment> _comments = [];
    private readonly List<Attachment> _attachments = [];
    private readonly List<TaskLink> _links = [];
    private readonly List<Reassignment> _reassignments = [];
    private readonly List<Checkpoint> _checkpoints = [];
    private readonly List<TaskSummary> _summaries = [];

    private TaskItem()
    {
        Title = null!;
        Description = null!;
        Reporter = null!;
    }

    private TaskItem(
        TaskItemId id,
        ProjectId projectId,
        TaskNumber number,
        string title,
        string description,
        Actor reporter,
        decimal position,
        DateTimeOffset now)
        : base(id)
    {
        ProjectId = projectId;
        Number = number;
        Title = title;
        Description = description;
        Reporter = reporter;
        Position = position;
        ReportedAt = now;
        UpdatedAt = now;
        Status = TaskStatus.Backlog;
    }

    public ProjectId ProjectId { get; private set; }

    public TaskNumber Number { get; private set; }

    public string Title { get; private set; }

    public string Description { get; private set; }

    public Actor Reporter { get; private set; }

    public Actor? Assignee { get; private set; }

    public DateTimeOffset ReportedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public DateTimeOffset? ResolvedAt { get; private set; }

    public Score? Score { get; private set; }

    public BranchName? WorkingBranch { get; private set; }

    public TaskStatus Status { get; private set; }

    // DECISION: A-11.5 fractional index supplied by the caller; status changes do not recompute it.
    public decimal Position { get; private set; }

    public BlockReason? Blocked { get; private set; }

    public IReadOnlyList<Comment> Comments => _comments.AsReadOnly();

    public IReadOnlyList<Attachment> Attachments => _attachments.AsReadOnly();

    public IReadOnlyList<TaskLink> Links => _links.AsReadOnly();

    public IReadOnlyList<Reassignment> Reassignments => _reassignments.AsReadOnly();

    public IReadOnlyList<Checkpoint> Checkpoints => _checkpoints.AsReadOnly();

    public IReadOnlyList<TaskSummary> Summaries => _summaries.AsReadOnly();

    public static Result<TaskItem> Create(
        ProjectId projectId,
        TaskNumber number,
        string? title,
        string? description,
        Actor reporter,
        decimal position,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(reporter);

        if (string.IsNullOrWhiteSpace(title))
        {
            return Result.Failure<TaskItem>(TaskErrors.TitleRequired);
        }

        var task = new TaskItem(
            TaskItemId.New(), projectId, number, title.Trim(), description?.Trim() ?? string.Empty, reporter, position, now);
        task.Raise(new TaskCreated(task.Id, projectId, number, reporter, now));

        return Result.Success(task);
    }

    public Result Move(decimal position, DateTimeOffset now)
    {
        if (Status == TaskStatus.Done)
        {
            return Result.Failure(TaskErrors.TaskClosed);
        }

        Position = position;
        UpdatedAt = now;

        return Result.Success();
    }

    // DECISION: TaskDetailsEdited is raised only when a trimmed value actually changes (flags per field); an edit to identical
    // text is a successful write that raises nothing. UpdatedAt is still set on a no-op: the optimistic version check of the
    // service layer needs the root to be Modified (see EfUnitOfWork.SaveChangesAsync).
    // DECISION: title null/blank -> TitleRequired; over-long text is rejected, never truncated. The task is left
    // untouched when any check fails (both fields are validated before either is applied).
    public Result EditDetails(string? title, string? description, Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status == TaskStatus.Done)
        {
            return Result.Failure(TaskErrors.TaskClosed);
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            return Result.Failure(TaskErrors.TitleRequired);
        }

        var newTitle = title.Trim();
        if (newTitle.Length > TitleMaxLength)
        {
            return Result.Failure(TaskErrors.TitleTooLong);
        }

        var newDescription = description?.Trim() ?? string.Empty;
        if (newDescription.Length > DescriptionMaxLength)
        {
            return Result.Failure(TaskErrors.DescriptionTooLong);
        }

        var titleChanged = newTitle != Title;
        var descriptionChanged = newDescription != Description;

        Title = newTitle;
        Description = newDescription;
        UpdatedAt = now;

        if (titleChanged || descriptionChanged)
        {
            Raise(new TaskDetailsEdited(Id, titleChanged, descriptionChanged, by, now));
        }

        return Result.Success();
    }

    // DECISION: guards in the K6 order (status, actor, block), then the score (C3): null keeps the existing one, and a task
    // that has none answers ScoreRequired. The status-change event carries the score the task is promoted with.
    public Result PromoteManually(Score? score, Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status != TaskStatus.Backlog)
        {
            return Result.Failure(TaskErrors.InvalidTransition);
        }

        if (by.IsAgent)
        {
            return Result.Failure(TaskErrors.ManualPromotionRequiresHuman);
        }

        if (Blocked is not null)
        {
            return Result.Failure(TaskErrors.Blocked);
        }

        if ((score ?? Score) is not { } effective)
        {
            return Result.Failure(TaskErrors.ScoreRequired);
        }

        Score = effective;

        return MoveTo(TaskStatus.ToDo, by, now, effective);
    }

    public Result PromoteToToDo(ReadyRefinement ready, Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(ready);
        ArgumentNullException.ThrowIfNull(by);

        if (Status != TaskStatus.Backlog)
        {
            return Result.Failure(TaskErrors.InvalidTransition);
        }

        if (ready.TaskItemId != Id)
        {
            return Result.Failure(TaskErrors.RoundMismatch);
        }

        if (Blocked is not null)
        {
            return Result.Failure(TaskErrors.Blocked);
        }

        Score = ready.ConfirmedScore;

        return MoveTo(TaskStatus.ToDo, by, now, ready.ConfirmedScore);
    }

    public Result StartDoing(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status != TaskStatus.ToDo)
        {
            return Result.Failure(TaskErrors.InvalidTransition);
        }

        if (Assignee is null)
        {
            return Result.Failure(TaskErrors.AssigneeRequired);
        }

        return Blocked is not null ? Result.Failure(TaskErrors.Blocked) : MoveTo(TaskStatus.Doing, by, now);
    }

    public Result SendToReview(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status != TaskStatus.Doing)
        {
            return Result.Failure(TaskErrors.InvalidTransition);
        }

        return Blocked is not null ? Result.Failure(TaskErrors.Blocked) : MoveTo(TaskStatus.Review, by, now);
    }

    // DECISION: rework (Review -> Doing) is a backward move, so a block does not prevent it.
    public Result ReturnToDoing(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        return Status != TaskStatus.Review
            ? Result.Failure(TaskErrors.InvalidTransition)
            : MoveTo(TaskStatus.Doing, by, now);
    }

    public Result Complete(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status != TaskStatus.Review)
        {
            return Result.Failure(TaskErrors.InvalidTransition);
        }

        if (Blocked is not null)
        {
            return Result.Failure(TaskErrors.Blocked);
        }

        ResolvedAt = now;

        return MoveTo(TaskStatus.Done, by, now);
    }

    // DECISION: a block is kept when the task goes back to Backlog (it must be cleared explicitly).
    // ADR 0135: from Done this reopens the task. ADR 0158: the assignee is removed.
    public Result ReturnToBacklog(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status == TaskStatus.Backlog)
        {
            return Result.Failure(TaskErrors.InvalidTransition);
        }

        ResolvedAt = null;

        return MoveTo(TaskStatus.Backlog, by, now);
    }

    /// <summary>
    /// A backward move to ToDo from Doing, Review or Done (ADR 0135), allowed while blocked. Block, score and working branch
    /// are kept, the assignee is removed (ADR 0158); from Done the task is reopened. Backlog goes to ToDo through <see cref="PromoteManually"/> only.
    /// </summary>
    public Result ReturnToToDo(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status is not (TaskStatus.Doing or TaskStatus.Review or TaskStatus.Done))
        {
            return Result.Failure(TaskErrors.InvalidTransition);
        }

        ResolvedAt = null;

        return MoveTo(TaskStatus.ToDo, by, now);
    }

    // DECISION (ADR 0158): the one exception to "a move into Backlog or ToDo unassigns". The assignee stays, so the hand-back handler
    // can Reassign the task to the human who delegated it; without a delegator the agent keeps it.
    // Score is kept too, and only ToDo, Doing and Review may escalate (A-11.7).
    public Result EscalateForMissingContext(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        return Status is TaskStatus.ToDo or TaskStatus.Doing or TaskStatus.Review
            ? MoveTo(TaskStatus.Backlog, by, now, keepAssignee: true)
            : Result.Failure(TaskErrors.InvalidTransition);
    }

    public Result Assign(Actor assignee, Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(assignee);
        ArgumentNullException.ThrowIfNull(by);

        if (Status == TaskStatus.Done)
        {
            return Result.Failure(TaskErrors.TaskClosed);
        }

        if (Assignee is not null)
        {
            return Result.Failure(TaskErrors.AlreadyAssigned);
        }

        // DECISION: a first assignment records no Reassignment (A-6) but raises TaskAssigned (task 3.4, closes gap G4 for the
        // activity side): it is the source of ActivityType.Assigned.
        Assignee = assignee;
        UpdatedAt = now;
        Raise(new TaskAssigned(Id, assignee, by, now));

        return Result.Success();
    }

    public Result Reassign(
        Actor to,
        Actor by,
        string? contextNote,
        string? instruction,
        BranchName? branch,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(to);
        ArgumentNullException.ThrowIfNull(by);

        if (Status == TaskStatus.Done)
        {
            return Result.Failure(TaskErrors.TaskClosed);
        }

        if (Assignee is null)
        {
            return Result.Failure(TaskErrors.AssigneeRequired);
        }

        if (to == Assignee)
        {
            return Result.Failure(TaskErrors.SameAssignee);
        }

        var effectiveBranch = branch ?? WorkingBranch;
        if (effectiveBranch is null)
        {
            return Result.Failure(TaskErrors.WorkingBranchRequired);
        }

        if (Assignee.IsHuman && to.IsAgent && string.IsNullOrWhiteSpace(instruction))
        {
            return Result.Failure(TaskErrors.InstructionRequired);
        }

        var from = Assignee;
        var trimmedInstruction = string.IsNullOrWhiteSpace(instruction) ? null : instruction.Trim();

        // ADR 0137: the context note is optional; blank is stored as null.
        var trimmedNote = string.IsNullOrWhiteSpace(contextNote) ? null : contextNote.Trim();

        _reassignments.Add(Reassignment.Create(from, to, trimmedNote, trimmedInstruction, effectiveBranch, by, now));
        Assignee = to;
        WorkingBranch = effectiveBranch;
        UpdatedAt = now;
        Raise(new TaskReassigned(Id, from, to, by, now));

        return Result.Success();
    }

    public Result FlagBlocked(string? reason, Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Status == TaskStatus.Done)
        {
            return Result.Failure(TaskErrors.TaskClosed);
        }

        if (Blocked is not null)
        {
            return Result.Failure(TaskErrors.AlreadyBlocked);
        }

        var blockReason = BlockReason.Create(reason, now, by.IsAgent);
        if (blockReason.IsFailure)
        {
            return Result.Failure(blockReason.Error);
        }

        // The Assignee is deliberately left unchanged; a handler of TaskBlocked stops agent work.
        Blocked = blockReason.Value;
        UpdatedAt = now;
        Raise(new TaskBlocked(Id, blockReason.Value.Text, by, now));

        return Result.Success();
    }

    public Result ClearBlock(Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (Blocked is null)
        {
            return Result.Failure(TaskErrors.NotBlocked);
        }

        Blocked = null;
        UpdatedAt = now;
        Raise(new TaskUnblocked(Id, by, now));

        return Result.Success();
    }

    public Result<Comment> AddComment(Actor author, string? body, CommentId? replyTo, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(author);

        if (string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure<Comment>(TaskErrors.CommentBodyRequired);
        }

        if (replyTo is { } parentId && _comments.All(c => c.Id != parentId))
        {
            return Result.Failure<Comment>(TaskErrors.CommentNotFound);
        }

        var comment = Comment.Create(author, body.Trim(), now, replyTo);
        _comments.Add(comment);
        UpdatedAt = now;
        Raise(new CommentAdded(Id, comment.Id, author, now));

        return Result.Success(comment);
    }

    public Result EditComment(CommentId commentId, Actor editor, string? body, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(editor);

        var comment = _comments.Find(c => c.Id == commentId);
        if (comment is null)
        {
            return Result.Failure(TaskErrors.CommentNotFound);
        }

        if (comment.Author.IsAgent)
        {
            return Result.Failure(TaskErrors.AgentCommentImmutable);
        }

        if (comment.Author != editor)
        {
            return Result.Failure(TaskErrors.NotCommentAuthor);
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure(TaskErrors.CommentBodyRequired);
        }

        // DECISION: an edit to an identical trimmed body is a successful write that changes nothing and raises nothing: the
        // comment keeps its EditedAt (no false "edited" mark). UpdatedAt is still set so the version check applies, as in EditDetails.
        var newBody = body.Trim();
        var changed = newBody != comment.Body;
        if (changed)
        {
            comment.Edit(newBody, now);
        }

        UpdatedAt = now;

        if (changed)
        {
            Raise(new CommentEdited(Id, comment.Id, editor, now));
        }

        return Result.Success();
    }

    // DECISION: A-11.9 the target is not checked for project membership or dependency cycles; the domain
    // cannot load other tasks. Duplicate means same target and same type.
    public Result<TaskLink> AddLink(TaskItemId target, Actor by, DateTimeOffset now, LinkType linkType = LinkType.RelatesTo)
    {
        ArgumentNullException.ThrowIfNull(by);

        if (!Enum.IsDefined(linkType))
        {
            throw new ArgumentOutOfRangeException(nameof(linkType), linkType, "Unknown link type.");
        }

        if (target == Id)
        {
            return Result.Failure<TaskLink>(TaskErrors.SelfLink);
        }

        if (_links.Exists(l => l.TargetTaskId == target && l.LinkType == linkType))
        {
            return Result.Failure<TaskLink>(TaskErrors.DuplicateLink);
        }

        var link = TaskLink.Create(target, linkType);
        _links.Add(link);
        UpdatedAt = now;
        Raise(new TaskLinkAdded(Id, link.Id, target, linkType, by, now));

        return Result.Success(link);
    }

    public Result RemoveLink(TaskLinkId linkId, Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        var link = _links.Find(l => l.Id == linkId);
        if (link is null)
        {
            return Result.Failure(TaskErrors.LinkNotFound);
        }

        _links.Remove(link);
        UpdatedAt = now;
        Raise(new TaskLinkRemoved(Id, link.Id, link.TargetTaskId, link.LinkType, by, now));

        return Result.Success();
    }

    public Result<Attachment> AddAttachment(
        AttachmentId id,
        string? fileName,
        string? contentType,
        long sizeBytes,
        long maxSizeBytes,
        string? storageKey,
        UserId uploadedBy,
        DateTimeOffset now)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxSizeBytes);

        if (string.IsNullOrWhiteSpace(fileName) || string.IsNullOrWhiteSpace(contentType)
            || string.IsNullOrWhiteSpace(storageKey) || sizeBytes <= 0)
        {
            return Result.Failure<Attachment>(TaskErrors.AttachmentInvalid);
        }

        if (sizeBytes > maxSizeBytes)
        {
            return Result.Failure<Attachment>(TaskErrors.AttachmentTooLarge);
        }

        var attachment = Attachment.Create(id, fileName.Trim(), contentType.Trim(), sizeBytes, storageKey.Trim(), uploadedBy, now);
        _attachments.Add(attachment);
        UpdatedAt = now;
        Raise(new AttachmentAdded(Id, attachment.Id, attachment.FileName, sizeBytes, Actor.Human(uploadedBy), now));

        return Result.Success(attachment);
    }

    /// <summary>
    /// Removes an attachment's metadata (ADR 0136), in any status including Done and while blocked, and returns it so the caller
    /// can delete the stored file after the commit.
    /// </summary>
    public Result<Attachment> RemoveAttachment(AttachmentId id, Actor by, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(by);

        var attachment = _attachments.Find(a => a.Id == id);
        if (attachment is null)
        {
            return Result.Failure<Attachment>(TaskErrors.AttachmentNotFound);
        }

        _attachments.Remove(attachment);
        UpdatedAt = now;
        Raise(new AttachmentRemoved(Id, attachment.Id, attachment.FileName, by, now));

        return Result.Success(attachment);
    }

    public Result<Checkpoint> AddCheckpoint(CheckpointKind kind, string? note, Actor author, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(author);

        if (!Enum.IsDefined(kind))
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown checkpoint kind.");
        }

        if (string.IsNullOrWhiteSpace(note))
        {
            return Result.Failure<Checkpoint>(TaskErrors.CheckpointNoteRequired);
        }

        var checkpoint = Checkpoint.Create(kind, note.Trim(), author, now);
        _checkpoints.Add(checkpoint);
        UpdatedAt = now;

        return Result.Success(checkpoint);
    }

    /// <summary>
    /// Appends a summary to the task's memory (P4, C15) and raises <see cref="TaskSummaryAdded"/>. <paramref name="runId"/> is the
    /// pipeline run the summary closes (the run-summary handler), null for a human note. The trimmed body is 1 to
    /// <see cref="TaskSummary.BodyMaxLength"/> characters.
    /// </summary>
    public Result<TaskSummary> AddSummary(
        Actor author, string? body, SummaryOutcome outcome, DateTimeOffset now, AgentRunId? runId = null)
    {
        ArgumentNullException.ThrowIfNull(author);

        if (!Enum.IsDefined(outcome))
        {
            throw new ArgumentOutOfRangeException(nameof(outcome), outcome, "Unknown summary outcome.");
        }

        if (string.IsNullOrWhiteSpace(body))
        {
            return Result.Failure<TaskSummary>(TaskErrors.SummaryBodyRequired);
        }

        var trimmed = body.Trim();
        if (trimmed.Length > TaskSummary.BodyMaxLength)
        {
            return Result.Failure<TaskSummary>(TaskErrors.SummaryBodyTooLong);
        }

        var summary = TaskSummary.Create(author, trimmed, outcome, now, runId);
        _summaries.Add(summary);
        UpdatedAt = now;
        Raise(new TaskSummaryAdded(Id, summary.Id, outcome, author, runId, now));

        return Result.Success(summary);
    }

    // Every status change goes through here, so the unassign rule of ADR 0158 holds for every caller.
    private Result MoveTo(TaskStatus to, Actor by, DateTimeOffset now, Score? score = null, bool keepAssignee = false)
    {
        var from = Status;
        Status = to;
        UpdatedAt = now;
        Raise(new TaskStatusChanged(Id, from, to, by, now, score));

        if (!keepAssignee)
        {
            switch (to)
            {
                case TaskStatus.Backlog:
                    ClearAssignee(UnassignReason.MovedToBacklog, by, now);
                    break;
                case TaskStatus.ToDo:
                    ClearAssignee(UnassignReason.MovedToToDo, by, now);
                    break;
            }
        }

        return Result.Success();
    }

    private void ClearAssignee(UnassignReason reason, Actor by, DateTimeOffset now)
    {
        if (Assignee is not { } from)
        {
            return;
        }

        Assignee = null;
        Raise(new TaskUnassigned(Id, from, by, reason, now));
    }
}
