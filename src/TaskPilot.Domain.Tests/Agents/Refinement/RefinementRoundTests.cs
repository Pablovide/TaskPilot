using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Refinement.RefinementTestData;

namespace TaskPilot.Domain.Tests.Agents.Refinement;

public sealed class RefinementRoundTests
{
    [Fact]
    public void CreateStartsOpenWithNumberedRoundAndQuestions()
    {
        var taskId = TaskItemId.New();

        var result = RefinementRound.Create(taskId, 1, 3, 1, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(8), [Draft("a"), Draft("b")], Rationale, AgentRunId.New(), Now);

        Assert.True(result.IsSuccess);
        var round = result.Value;
        Assert.Equal(taskId, round.TaskItemId);
        Assert.Equal(2, round.RoundNumber);
        Assert.Equal(RefinementOutcome.Open, round.Outcome);
        Assert.Equal(8, round.ProposedScore.Value);
        Assert.Null(round.ConfirmedScore);
        Assert.Equal(2, round.Questions.Count);
        Assert.All(round.Questions, q => Assert.False(q.IsAnswered));
    }

    [Fact]
    public void CreateFailsWhenMaxRoundsAlreadyReached()
    {
        var result = RefinementRound.Create(TaskItemId.New(), 3, 3, 3, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [], Rationale, AgentRunId.New(), Now);

        Assert.Equal(RefinementErrors.MaxRoundsReached, result.Error);
    }

    [Fact]
    public void CreateAllowsLastRoundBelowCustomMax()
    {
        var result = RefinementRound.Create(TaskItemId.New(), 4, 5, 4, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [], Rationale, AgentRunId.New(), Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(5, result.Value.RoundNumber);
    }

    [Fact]
    public void CreateFailsWhenCustomMaxIsReached()
    {
        var result = RefinementRound.Create(TaskItemId.New(), 1, 1, 1, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [], Rationale, AgentRunId.New(), Now);

        Assert.Equal(RefinementErrors.MaxRoundsReached, result.Error);
    }

    [Fact]
    public void CreateFailsWithoutTask()
    {
        var result = RefinementRound.Create(default, 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [], Rationale, AgentRunId.New(), Now);

        Assert.Equal(RefinementErrors.TaskRequired, result.Error);
    }

    [Fact]
    public void CreateFailsWithoutProposedScore()
    {
        var result = RefinementRound.Create(TaskItemId.New(), 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, default, [], Rationale, AgentRunId.New(), Now);

        Assert.Equal(RefinementErrors.ScoreRequired, result.Error);
    }

    [Fact]
    public void CreateFailsWhenQuestionTextIsBlank()
    {
        var result = RefinementRound.Create(TaskItemId.New(), 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [Draft(" ")], Rationale, AgentRunId.New(), Now);

        Assert.Equal(RefinementErrors.QuestionTextRequired, result.Error);
    }

    [Fact]
    public void CreateFailsWhenQuestionCommentIsMissing()
    {
        var result = RefinementRound.Create(TaskItemId.New(), 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [new QuestionDraft("text", default)], Rationale, AgentRunId.New(), Now);

        Assert.Equal(RefinementErrors.CommentRequired, result.Error);
    }

    [Fact]
    public void CreateThrowsForInvalidCounters()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => RefinementRound.Create(TaskItemId.New(), -1, 3, -1, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [], Rationale, AgentRunId.New(), Now));
        Assert.Throws<ArgumentOutOfRangeException>(() => RefinementRound.Create(TaskItemId.New(), 0, 0, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [], Rationale, AgentRunId.New(), Now));
        Assert.Throws<ArgumentNullException>(() => RefinementRound.Create(TaskItemId.New(), 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), null!, Rationale, AgentRunId.New(), Now));
    }

    [Fact]
    public void AnswerQuestionLinksAnswerComment()
    {
        var round = Round();
        var question = round.Questions[0];
        var answer = CommentId.New();
        var at = Now.AddMinutes(5);

        var result = round.AnswerQuestion(question.Id, answer, at);

        Assert.True(result.IsSuccess);
        Assert.Equal(answer, question.AnswerCommentId);
        Assert.Equal(at, question.AnsweredAt);
        Assert.True(question.IsAnswered);
    }

    [Fact]
    public void AnswerQuestionFailsForUnknownQuestion()
    {
        var round = Round();

        var result = round.AnswerQuestion(RefinementQuestionId.New(), CommentId.New(), Now);

        Assert.Equal(RefinementErrors.QuestionNotFound, result.Error);
    }

    [Fact]
    public void AnswerQuestionFailsWhenAlreadyAnswered()
    {
        var round = Round();
        var question = round.Questions[0];
        var first = CommentId.New();
        Ok(round.AnswerQuestion(question.Id, first, Now));

        var result = round.AnswerQuestion(question.Id, CommentId.New(), Now);

        Assert.Equal(RefinementErrors.AlreadyAnswered, result.Error);
        Assert.Equal(first, question.AnswerCommentId);
    }

    [Fact]
    public void AnswerQuestionFailsWithoutAnswerComment()
    {
        var round = Round();

        var result = round.AnswerQuestion(round.Questions[0].Id, default, Now);

        Assert.Equal(RefinementErrors.CommentRequired, result.Error);
        Assert.False(round.Questions[0].IsAnswered);
    }

    [Fact]
    public void AnswerQuestionFailsWhenRoundIsNotOpen()
    {
        var round = Round(1);
        AnswerAll(round);
        Ok(Evaluate(round, RefinementOutcome.NeedsAnotherRound));

        var result = round.AnswerQuestion(round.Questions[0].Id, CommentId.New(), Now);

        Assert.Equal(RefinementErrors.NotOpen, result.Error);
    }

    [Fact]
    public void EvaluateFailsWhileQuestionsAreUnanswered()
    {
        var round = Round(2);
        Ok(round.AnswerQuestion(round.Questions[0].Id, CommentId.New(), Now));

        var result = Evaluate(round, RefinementOutcome.Ready);

        Assert.Equal(RefinementErrors.QuestionsUnanswered, result.Error);
        Assert.Equal(RefinementOutcome.Open, round.Outcome);
        Assert.Empty(round.DomainEvents);
    }

    [Fact]
    public void EvaluateReadyCopiesProposalIntoConfirmedScoreAndRaisesEvent()
    {
        var round = Round(2, 13);
        AnswerAll(round);

        var result = Evaluate(round, RefinementOutcome.Ready);

        Assert.True(result.IsSuccess);
        Assert.Equal(RefinementOutcome.Ready, round.Outcome);
        Assert.Equal(13, round.ConfirmedScore?.Value);
        var raised = Assert.IsType<RefinementRoundEvaluated>(Assert.Single(round.DomainEvents));
        Assert.Equal(round.Id, raised.RoundId);
        Assert.Equal(round.TaskItemId, raised.TaskItemId);
        Assert.Equal(RefinementOutcome.Ready, raised.Outcome);
        Assert.Equal(Actor.Agent(), raised.Actor);
        Assert.Equal(Now, raised.OccurredAt);
    }

    [Fact]
    public void EvaluateNeedsAnotherRoundKeepsScoreUnconfirmed()
    {
        var round = Round(1);
        AnswerAll(round);

        var result = Evaluate(round, RefinementOutcome.NeedsAnotherRound);

        Assert.True(result.IsSuccess);
        Assert.Equal(RefinementOutcome.NeedsAnotherRound, round.Outcome);
        Assert.Null(round.ConfirmedScore);
        Assert.Single(round.DomainEvents);
    }

    [Fact]
    public void EvaluateWorksImmediatelyForRoundWithoutQuestions()
    {
        var round = Round(0);

        Assert.True(Evaluate(round, RefinementOutcome.Ready).IsSuccess);
    }

    [Theory]
    [InlineData(RefinementOutcome.Open)]
    [InlineData((RefinementOutcome)99)]
    public void EvaluateFailsForInvalidVerdict(RefinementOutcome verdict)
    {
        var round = Round(0);

        var result = Evaluate(round, verdict);

        Assert.Equal(RefinementErrors.InvalidVerdict, result.Error);
        Assert.Equal(RefinementOutcome.Open, round.Outcome);
    }

    [Fact]
    public void EvaluateFailsWhenAlreadyEvaluated()
    {
        var round = ReadyRound();

        var result = Evaluate(round, RefinementOutcome.NeedsAnotherRound);

        Assert.Equal(RefinementErrors.NotOpen, result.Error);
        Assert.Equal(RefinementOutcome.Ready, round.Outcome);
    }

    [Fact]
    public void ConfirmScoreLetsHumanOverrideProposal()
    {
        var round = ReadyRound(5);

        var result = round.ConfirmScore(ScoreOf(8), UserId.New());

        Assert.True(result.IsSuccess);
        Assert.Equal(8, round.ConfirmedScore?.Value);
        Assert.Equal(5, round.ProposedScore.Value);
    }

    [Fact]
    public void ConfirmScoreFailsWhenRoundIsNotReady()
    {
        var round = Round(0);

        var result = round.ConfirmScore(ScoreOf(8), UserId.New());

        Assert.Equal(RefinementErrors.NotReady, result.Error);
        Assert.Null(round.ConfirmedScore);
    }

    [Fact]
    public void ConfirmScoreFailsWithoutHumanUser()
    {
        var round = ReadyRound(5);

        var result = round.ConfirmScore(ScoreOf(8), default);

        Assert.Equal(RefinementErrors.HumanRequired, result.Error);
        Assert.Equal(5, round.ConfirmedScore?.Value);
    }

    [Fact]
    public void ConfirmScoreFailsWithoutValidScore()
    {
        var round = ReadyRound(5);

        var result = round.ConfirmScore(default, UserId.New());

        Assert.Equal(RefinementErrors.ScoreRequired, result.Error);
        Assert.Equal(5, round.ConfirmedScore?.Value);
    }

    [Fact]
    public void ToReadyRefinementReturnsConfirmedScoreOfReadyRound()
    {
        var round = ReadyRound(3);
        Ok(round.ConfirmScore(ScoreOf(2), UserId.New()));

        var result = round.ToReadyRefinement();

        Assert.True(result.IsSuccess);
        Assert.Equal(round.Id, result.Value.RoundId);
        Assert.Equal(round.TaskItemId, result.Value.TaskItemId);
        Assert.Equal(2, result.Value.ConfirmedScore.Value);
    }

    [Fact]
    public void ToReadyRefinementFailsWhileOpen()
    {
        var result = Round().ToReadyRefinement();

        Assert.Equal(RefinementErrors.NotReady, result.Error);
    }

    [Fact]
    public void ToReadyRefinementFailsWhenAnotherRoundIsNeeded()
    {
        var round = Round(0);
        Ok(Evaluate(round, RefinementOutcome.NeedsAnotherRound));

        var result = round.ToReadyRefinement();

        Assert.Equal(RefinementErrors.NotReady, result.Error);
    }

    [Fact]
    public void QuestionsCannotBeMutatedThroughTheExposedList()
    {
        Assert.False(Round().Questions is List<RefinementQuestion>);
    }
}
