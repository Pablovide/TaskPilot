using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Refinement;

public sealed class RefinementRound : AggregateRoot<RefinementRoundId>
{
    public const int DefaultMaxRounds = 3;

    private readonly List<RefinementQuestion> _questions = [];

    private RefinementRound()
    {
    }

    private RefinementRound(TaskItemId taskItemId, int roundNumber, Score proposedScore, DateTimeOffset createdAt)
        : base(RefinementRoundId.New())
    {
        TaskItemId = taskItemId;
        RoundNumber = roundNumber;
        ProposedScore = proposedScore;
        Outcome = RefinementOutcome.Open;
        CreatedAt = createdAt;
    }

    public TaskItemId TaskItemId { get; private set; }

    public int RoundNumber { get; private set; }

    public Score ProposedScore { get; private set; }

    public RefinementOutcome Outcome { get; private set; }

    public Score? ConfirmedScore { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? EvaluatedAt { get; private set; }

    public IReadOnlyList<RefinementQuestion> Questions => _questions;

    /// <summary>Opens a new round. <paramref name="existingRounds"/> is the number of rounds the task already has.</summary>
    // DECISION: whether a new round may start while the previous one is still Open is not enforced here,
    // because only the round count is passed in; the application decides (A-5, suggested: no).
    // DECISION: a round may have zero questions and then be evaluated immediately (A-5).
    // DECISION: the domain does not check that the question comments belong to the task; the application does.
    public static Result<RefinementRound> Create(
        TaskItemId taskItemId,
        int existingRounds,
        int maxRounds,
        Score proposed,
        IReadOnlyList<QuestionDraft> questions,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentOutOfRangeException.ThrowIfNegative(existingRounds);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRounds, 1);

        if (taskItemId.Value == Guid.Empty)
        {
            return Result.Failure<RefinementRound>(RefinementErrors.TaskRequired);
        }

        if (existingRounds >= maxRounds)
        {
            return Result.Failure<RefinementRound>(RefinementErrors.MaxRoundsReached);
        }

        if (proposed.Value == 0)
        {
            return Result.Failure<RefinementRound>(RefinementErrors.ScoreRequired);
        }

        foreach (var draft in questions)
        {
            if (draft is null || string.IsNullOrWhiteSpace(draft.Text))
            {
                return Result.Failure<RefinementRound>(RefinementErrors.QuestionTextRequired);
            }

            if (draft.QuestionCommentId.Value == Guid.Empty)
            {
                return Result.Failure<RefinementRound>(RefinementErrors.CommentRequired);
            }
        }

        var round = new RefinementRound(taskItemId, existingRounds + 1, proposed, now);
        round._questions.AddRange(questions.Select(q => RefinementQuestion.Create(q.Text.Trim(), q.QuestionCommentId)));
        return round;
    }

    public Result AnswerQuestion(RefinementQuestionId questionId, CommentId answer, DateTimeOffset now)
    {
        if (Outcome != RefinementOutcome.Open)
        {
            return Result.Failure(RefinementErrors.NotOpen);
        }

        var question = _questions.Find(q => q.Id == questionId);
        if (question is null)
        {
            return Result.Failure(RefinementErrors.QuestionNotFound);
        }

        if (question.IsAnswered)
        {
            return Result.Failure(RefinementErrors.AlreadyAnswered);
        }

        if (answer.Value == Guid.Empty)
        {
            return Result.Failure(RefinementErrors.CommentRequired);
        }

        question.Answer(answer, now);
        return Result.Success();
    }

    /// <summary>The analyst agent decides the round: Ready (proposal becomes the confirmed score) or NeedsAnotherRound.</summary>
    public Result Evaluate(RefinementOutcome verdict, DateTimeOffset now)
    {
        if (Outcome != RefinementOutcome.Open)
        {
            return Result.Failure(RefinementErrors.NotOpen);
        }

        if (verdict is not (RefinementOutcome.Ready or RefinementOutcome.NeedsAnotherRound))
        {
            return Result.Failure(RefinementErrors.InvalidVerdict);
        }

        if (_questions.Exists(q => !q.IsAnswered))
        {
            return Result.Failure(RefinementErrors.QuestionsUnanswered);
        }

        Outcome = verdict;
        EvaluatedAt = now;
        if (verdict == RefinementOutcome.Ready)
        {
            ConfirmedScore = ProposedScore;
        }

        Raise(new RefinementRoundEvaluated(Id, TaskItemId, verdict, Actor.Agent(), now));
        return Result.Success();
    }

    /// <summary>A human may overwrite the proposed score while the round is Ready.</summary>
    // DECISION: the domain cannot know whether the task was already promoted; the application must not confirm after promotion (A-5).
    public Result ConfirmScore(Score score, UserId human, DateTimeOffset now)
    {
        if (human.Value == Guid.Empty)
        {
            return Result.Failure(RefinementErrors.HumanRequired);
        }

        if (Outcome != RefinementOutcome.Ready)
        {
            return Result.Failure(RefinementErrors.NotReady);
        }

        if (score.Value == 0)
        {
            return Result.Failure(RefinementErrors.ScoreRequired);
        }

        ConfirmedScore = score;
        return Result.Success();
    }

    public Result<ReadyRefinement> ToReadyRefinement()
    {
        if (Outcome != RefinementOutcome.Ready || ConfirmedScore is not { } confirmed)
        {
            return Result.Failure<ReadyRefinement>(RefinementErrors.NotReady);
        }

        return ReadyRefinement.Create(Id, TaskItemId, confirmed);
    }
}
