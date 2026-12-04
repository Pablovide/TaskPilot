using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks;

public static class TaskErrors
{
    public static readonly DomainError NotFound = DomainError.NotFound(
        "Tasks.NotFound", "The task does not exist or is not accessible.");

    public static readonly DomainError CursorInvalid = DomainError.Validation(
        "Tasks.CursorInvalid", "The cursor is not valid.");

    public static readonly DomainError InvalidTransition = DomainError.Conflict(
        "Tasks.InvalidTransition", "The task cannot move to that status from its current status.");

    public static readonly DomainError TitleRequired = DomainError.Validation(
        "Tasks.TitleRequired", "A task needs a title.");

    public static readonly DomainError CommentBodyTooLong = DomainError.Validation(
        "Tasks.CommentBodyTooLong", "A comment body can have at most 10000 characters.");

    public static readonly DomainError TitleTooLong = DomainError.Validation(
        "Tasks.TitleTooLong", "A task title can have at most 200 characters.");

    public static readonly DomainError DescriptionTooLong = DomainError.Validation(
        "Tasks.DescriptionTooLong", "A task description can have at most 20000 characters.");

    public static readonly DomainError ManualPromotionRequiresHuman = DomainError.Forbidden(
        "Tasks.ManualPromotionRequiresHuman", "Only a human can promote a task from Backlog to ToDo by hand.");

    public static readonly DomainError ScoreRequired = DomainError.Validation(
        "Tasks.ScoreRequired", "Moving a task from Backlog to ToDo needs a score.");

    public static readonly DomainError ScoreNotAllowed = DomainError.Validation(
        "Tasks.ScoreNotAllowed", "A score can only be given when moving a task from Backlog to ToDo.");

    public static readonly DomainError AssigneeNotAccessible = DomainError.Validation(
        "Tasks.AssigneeNotAccessible", "The assignee does not exist, is inactive or has no access to the project.");

    public static readonly DomainError AssigneeRequired = DomainError.Validation(
        "Tasks.AssigneeRequired", "The task needs an assignee for this operation.");

    public static readonly DomainError AlreadyAssigned = DomainError.Conflict(
        "Tasks.AlreadyAssigned", "The task already has an assignee; reassign it instead.");

    public static readonly DomainError SameAssignee = DomainError.Conflict(
        "Tasks.SameAssignee", "The task is already assigned to that actor.");

    public static readonly DomainError ContextNoteRequired = DomainError.Validation(
        "Tasks.ContextNoteRequired", "A reassignment needs a non-empty context note.");

    public static readonly DomainError InstructionRequired = DomainError.Validation(
        "Tasks.InstructionRequired", "Handing a task from a human to the agent needs a non-empty instruction.");

    public static readonly DomainError WorkingBranchRequired = DomainError.Validation(
        "Tasks.WorkingBranchRequired", "A reassignment needs a working branch, provided or already set.");

    public static readonly DomainError TaskClosed = DomainError.Conflict(
        "Tasks.TaskClosed", "A task in Done cannot be changed this way.");

    public static readonly DomainError RoundMismatch = DomainError.Validation(
        "Tasks.RoundMismatch", "The refinement round does not belong to this task.");

    public static readonly DomainError Blocked = DomainError.Conflict(
        "Tasks.Blocked", "A blocked task cannot move forward.");

    public static readonly DomainError AlreadyBlocked = DomainError.Conflict(
        "Tasks.AlreadyBlocked", "The task is already blocked.");

    public static readonly DomainError NotBlocked = DomainError.Conflict(
        "Tasks.NotBlocked", "The task is not blocked.");

    public static readonly DomainError BlockReasonRequired = DomainError.Validation(
        "Tasks.BlockReasonRequired", "A block needs a non-empty reason.");

    public static readonly DomainError SelfLink = DomainError.Validation(
        "Tasks.SelfLink", "A task cannot be linked to itself.");

    public static readonly DomainError DuplicateLink = DomainError.Conflict(
        "Tasks.DuplicateLink", "The task already has a link of that type to the target.");

    public static readonly DomainError LinkNotFound = DomainError.NotFound(
        "Tasks.LinkNotFound", "The task has no such link.");

    public static readonly DomainError CommentBodyRequired = DomainError.Validation(
        "Tasks.CommentBodyRequired", "A comment needs a non-empty body.");

    public static readonly DomainError CommentNotFound = DomainError.NotFound(
        "Tasks.CommentNotFound", "The task has no such comment.");

    public static readonly DomainError NotCommentAuthor = DomainError.Forbidden(
        "Tasks.NotCommentAuthor", "Only the author can edit a comment.");

    public static readonly DomainError AgentCommentImmutable = DomainError.Forbidden(
        "Tasks.AgentCommentImmutable", "Comments written by the agent cannot be edited.");

    public static readonly DomainError AttachmentInvalid = DomainError.Validation(
        "Tasks.AttachmentInvalid", "An attachment needs a file name, content type, storage key and a size above zero.");

    public static readonly DomainError AttachmentTooLarge = DomainError.Validation(
        "Tasks.AttachmentTooLarge", "The attachment exceeds the maximum allowed size.");

    public static readonly DomainError AttachmentNotFound = DomainError.NotFound(
        "Tasks.AttachmentNotFound", "The task has no such attachment.");

    public static readonly DomainError AttachmentContentMissing = DomainError.NotFound(
        "Tasks.AttachmentContentMissing", "The attachment exists but its stored content is missing.");

    public static readonly DomainError LinkTargetInvalid = DomainError.Validation(
        "Tasks.LinkTargetInvalid", "The link target does not exist, is not accessible or belongs to another project.");

    public static readonly DomainError CheckpointNoteRequired = DomainError.Validation(
        "Tasks.CheckpointNoteRequired", "A checkpoint needs a non-empty note.");

    public static readonly DomainError SummaryBodyRequired = DomainError.Validation(
        "Tasks.SummaryBodyRequired", "A task summary needs a non-empty body.");

    /// <summary>C15, C30: a summary body is at most 4000 characters (400).</summary>
    public static readonly DomainError SummaryBodyTooLong = DomainError.Validation(
        "Tasks.SummaryBodyTooLong", "A task summary body can have at most 4000 characters.");

    /// <summary>C30: AddTaskSummary without an outcome (400; request validation, the domain takes a defined enum).</summary>
    public static readonly DomainError SummaryOutcomeRequired = DomainError.Validation(
        "Tasks.SummaryOutcomeRequired", "A task summary needs an outcome.");

    /// <summary>P3, C13: a hand-over to the agent needs the task in ToDo or Doing (409).</summary>
    public static readonly DomainError AgentHandoverNotAllowed = DomainError.Conflict(
        "Tasks.AgentHandoverNotAllowed", "Only a task in ToDo or Doing can be handed over to the agent.");

    /// <summary>P3, C13: an agent-assigned task cannot go back to a human while a run of any kind is Queued or Running (409).</summary>
    public static readonly DomainError AgentRunActive = DomainError.Conflict(
        "Tasks.AgentRunActive", "The task has an active agent run; cancel the agent run first.");

    public static readonly DomainError ActivityDataRequired = DomainError.Validation(
        "Tasks.ActivityDataRequired", "An activity entry needs data.");

    public static readonly DomainError ActivityModelInvalid = DomainError.Validation(
        "Tasks.ActivityModelInvalid", "The model of an activity entry must be between 1 and 200 characters.");

    public static readonly DomainError ActivityCostInvalid = DomainError.Validation(
        "Tasks.ActivityCostInvalid", "The estimated cost of an activity entry cannot be negative.");
}
