using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Refinement;

public sealed class RefinementRound : AggregateRoot<RefinementRoundId>
{
    public const int DefaultMaxRounds = 3;

    /// <summary>Maximum length of <see cref="Rationale"/> and <see cref="EvaluationRationale"/> (R7: 1-2000 characters).</summary>
    public const int RationaleMaxLength = 2000;

    private readonly List<RefinementQuestion> _questions = [];

    private RefinementRound()
    {
        Rationale = string.Empty;
    }

    private RefinementRound(
        TaskItemId taskItemId,
        int roundNumber,
        Score proposedScore,
        string rationale,
        AgentRunId? producedByRunId,
        DateTimeOffset createdAt,
        bool startedByRetry)
        : base(RefinementRoundId.New())
    {
        TaskItemId = taskItemId;
        RoundNumber = roundNumber;
        ProposedScore = proposedScore;
        Rationale = rationale;
        ProducedByRunId = producedByRunId;
        Outcome = RefinementOutcome.Open;
        CreatedAt = createdAt;
        StartedByRetry = startedByRetry;
    }

    public TaskItemId TaskItemId { get; private set; }

    public int RoundNumber { get; private set; }

    public Score ProposedScore { get; private set; }

    public RefinementOutcome Outcome { get; private set; }

    public Score? ConfirmedScore { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? EvaluatedAt { get; private set; }

    /// <summary>Set when a manual retry closed the round unevaluated (ADR 0138).</summary>
    public DateTimeOffset? SupersededAt { get; private set; }

    /// <summary>True when the run that opened the round was a manual retry; it starts a new automatic chain.</summary>
    public bool StartedByRetry { get; private set; }

    /// <summary>The analyst's reasoning for the proposed score when the round was opened (C7, closes gap R11).</summary>
    public string Rationale { get; private set; }

    /// <summary>The analyst run that opened the round; null for rounds created outside a run (demo seed, rows before 3.6).</summary>
    public AgentRunId? ProducedByRunId { get; private set; }

    /// <summary>The analyst's reasoning when it evaluated the round; null while Open.</summary>
    public string? EvaluationRationale { get; private set; }

    /// <summary>The analyst run that evaluated the round; null while Open or when evaluated outside a run.</summary>
    public AgentRunId? EvaluatedByRunId { get; private set; }

    public IReadOnlyList<RefinementQuestion> Questions => _questions.AsReadOnly();

    /// <summary>
    /// Opens a new round. <paramref name="totalRounds"/> is the number of rounds the task already has and
    /// <paramref name="chainRounds"/> how many of them belong to the current automatic chain (since, and including, the latest
    /// round started by a retry). Every round respects <paramref name="maxManualRounds"/>; only a round that is not
    /// <paramref name="startedByRetry"/> also respects <paramref name="maxRounds"/> (ADR 0138).
    /// </summary>
    // DECISION: whether a new round may start while the previous one is still Open is not enforced here,
    // because only the round count is passed in; the application decides (A-5, suggested: no).
    // DECISION: a round may have zero questions and then be evaluated immediately (A-5).
    // DECISION: the domain does not check that the question comments belong to the task; the application does.
    // DECISION (C7): producedBy is nullable so the demo seed (no run) keeps working; every analyst-created round passes its run.
    public static Result<RefinementRound> Create(
        TaskItemId taskItemId,
        int chainRounds,
        int maxRounds,
        int totalRounds,
        int maxManualRounds,
        bool startedByRetry,
        Score proposed,
        IReadOnlyList<QuestionDraft> questions,
        string rationale,
        AgentRunId? producedBy,
        DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(questions);
        ArgumentOutOfRangeException.ThrowIfNegative(chainRounds);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRounds, 1);
        ArgumentOutOfRangeException.ThrowIfLessThan(totalRounds, chainRounds);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxManualRounds, 1);

        if (taskItemId.Value == Guid.Empty)
        {
            return Result.Failure<RefinementRound>(RefinementErrors.TaskRequired);
        }

        if (totalRounds >= maxManualRounds || (!startedByRetry && chainRounds >= maxRounds))
        {
            return Result.Failure<RefinementRound>(RefinementErrors.MaxRoundsReached);
        }

        if (proposed.Value == 0)
        {
            return Result.Failure<RefinementRound>(RefinementErrors.ScoreRequired);
        }

        if (NormalizeRationale(rationale) is not { } trimmedRationale)
        {
            return Result.Failure<RefinementRound>(RefinementErrors.RationaleRequired);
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

        var round = new RefinementRound(taskItemId, totalRounds + 1, proposed, trimmedRationale, producedBy, now, startedByRetry);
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

    /// <summary>
    /// The analyst agent decides the round (C7) and records its latest proposal: <paramref name="proposedScore"/> replaces
    /// <see cref="ProposedScore"/>; Ready also sets <see cref="ConfirmedScore"/> to it, NeedsAnotherRound leaves it null.
    /// </summary>
    public Result Evaluate(
        RefinementOutcome verdict,
        Score proposedScore,
        string rationale,
        AgentRunId? evaluatedBy,
        DateTimeOffset now)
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

        if (proposedScore.Value == 0)
        {
            return Result.Failure(RefinementErrors.ScoreRequired);
        }

        if (NormalizeRationale(rationale) is not { } trimmedRationale)
        {
            return Result.Failure(RefinementErrors.RationaleRequired);
        }

        Outcome = verdict;
        EvaluatedAt = now;
        ProposedScore = proposedScore;
        EvaluationRationale = trimmedRationale;
        EvaluatedByRunId = evaluatedBy;
        if (verdict == RefinementOutcome.Ready)
        {
            ConfirmedScore = proposedScore;
        }

        Raise(new RefinementRoundEvaluated(
            Id, TaskItemId, RoundNumber, verdict, ProposedScore, ConfirmedScore, _questions.Count, Actor.Agent(), now));
        return Result.Success();
    }

    // DECISION (ADR 0138): no domain event; the timeline row of the retry is the AgentRunRetried of the new run.
    /// <summary>A manual retry closes an Open round, answered or not, as NeedsAnotherRound so the new round starts clean.</summary>
    public Result Supersede(DateTimeOffset now)
    {
        if (Outcome != RefinementOutcome.Open)
        {
            return Result.Failure(RefinementErrors.NotOpen);
        }

        Outcome = RefinementOutcome.NeedsAnotherRound;
        SupersededAt = now;
        return Result.Success();
    }

    /// <summary>
    /// The analyst could not promote the task after evaluating this round Ready (R8: blocked or no longer in Backlog). The pending
    /// <see cref="RefinementRoundEvaluated"/> of that evaluation carries <paramref name="errorCode"/>, so the timeline shows one
    /// entry (review 1 R1-15). Valid only on a Ready round whose evaluation was not saved yet; otherwise a programming error.
    /// </summary>
    public void RecordPromotionFailure(string errorCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(errorCode);
        var pending = DomainEvents.OfType<RefinementRoundEvaluated>().LastOrDefault();
        if (Outcome != RefinementOutcome.Ready || pending is null)
        {
            throw new InvalidOperationException("Only a Ready evaluation that is not saved yet can record a promotion failure.");
        }

        ReplacePendingEvent(pending, pending with { PromotionError = errorCode.Trim() });
    }

    /// <summary>A human may overwrite the proposed score while the round is Ready.</summary>
    // DECISION: the domain cannot know whether the task was already promoted; the application must not confirm after promotion (A-5).
    public Result ConfirmScore(Score score, UserId human)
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

    private static string? NormalizeRationale(string? rationale)
    {
        var trimmed = rationale?.Trim();
        return string.IsNullOrEmpty(trimmed) || trimmed.Length > RationaleMaxLength ? null : trimmed;
    }
}
