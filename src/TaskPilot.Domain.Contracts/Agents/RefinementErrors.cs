using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Agents;

public static class RefinementErrors
{
    public static readonly DomainError MaxRoundsReached = DomainError.Conflict(
        "Refinement.MaxRoundsReached", "The task already used the maximum number of refinement rounds.");

    public static readonly DomainError QuestionsUnanswered = DomainError.Conflict(
        "Refinement.QuestionsUnanswered", "All questions must be answered before the round is evaluated.");

    public static readonly DomainError QuestionNotFound = DomainError.NotFound(
        "Refinement.QuestionNotFound", "The question does not belong to this round.");

    public static readonly DomainError AlreadyAnswered = DomainError.Conflict(
        "Refinement.AlreadyAnswered", "The question was already answered.");

    public static readonly DomainError NotOpen = DomainError.Conflict(
        "Refinement.NotOpen", "The refinement round is not open.");

    public static readonly DomainError NotReady = DomainError.Conflict(
        "Refinement.NotReady", "The refinement round is not ready.");

    public static readonly DomainError HumanRequired = DomainError.Forbidden(
        "Refinement.HumanRequired", "Only a human can confirm the score.");

    public static readonly DomainError ScoreRequired = DomainError.Validation(
        "Refinement.ScoreRequired", "A valid score is required.");

    public static readonly DomainError TaskRequired = DomainError.Validation(
        "Refinement.TaskRequired", "A task is required.");

    public static readonly DomainError QuestionTextRequired = DomainError.Validation(
        "Refinement.QuestionTextRequired", "Question text cannot be empty.");

    public static readonly DomainError CommentRequired = DomainError.Validation(
        "Refinement.CommentRequired", "A comment reference is required.");

    public static readonly DomainError InvalidVerdict = DomainError.Validation(
        "Refinement.InvalidVerdict", "A round can only be evaluated as Ready or NeedsAnotherRound.");

    public static readonly DomainError RationaleRequired = DomainError.Validation(
        "Refinement.RationaleRequired", "A rationale of 1 to 2000 characters is required.");

    public static readonly DomainError AlreadyPromoted = DomainError.Conflict(
        "Refinement.AlreadyPromoted", "The task already left Backlog, so the refinement score can no longer change.");
}
