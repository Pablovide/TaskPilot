using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using static TaskPilot.Domain.Tests.Agents.Refinement.RefinementTestData;

namespace TaskPilot.Domain.Tests.Agents.Refinement;

public sealed class RefinementRoundLimitTests
{
    [Fact]
    public void DefaultMaximumIsThreeRounds()
    {
        Assert.Equal(3, RefinementRound.DefaultMaxRounds);
    }

    [Fact]
    public void ThirdRoundIsAllowedUnderTheDefaultMaximum()
    {
        var result = RefinementRound.Create(TaskItemId.New(), 2, RefinementRound.DefaultMaxRounds, 2, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [], Rationale, AgentRunId.New(), Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(3, result.Value.RoundNumber);
    }

    [Fact]
    public void FourthRoundFailsUnderTheDefaultMaximum()
    {
        var result = RefinementRound.Create(TaskItemId.New(), 3, RefinementRound.DefaultMaxRounds, 3, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [], Rationale, AgentRunId.New(), Now);

        Assert.True(result.IsFailure);
        Assert.Equal(RefinementErrors.MaxRoundsReached, result.Error);
    }

    [Fact]
    public void ConfirmScoreFailsWhenAnotherRoundIsNeeded()
    {
        var round = Round(0);
        Ok(Evaluate(round, RefinementOutcome.NeedsAnotherRound));

        var result = round.ConfirmScore(ScoreOf(8), UserId.New());

        Assert.Equal(RefinementErrors.NotReady, result.Error);
        Assert.Null(round.ConfirmedScore);
    }

    [Fact]
    public void AnswerQuestionFailsOnceTheRoundIsReady()
    {
        var round = ReadyRound();

        var result = round.AnswerQuestion(round.Questions[0].Id, CommentId.New(), Now);

        Assert.Equal(RefinementErrors.NotOpen, result.Error);
    }

    [Fact]
    public void EvaluateRaisesOneEventPerRound()
    {
        var round = ReadyRound();

        Assert.Single(round.DomainEvents);
        Assert.Equal(RefinementOutcome.Ready, Assert.IsType<RefinementRoundEvaluated>(round.DomainEvents[0]).Outcome);
    }

    [Fact]
    public void FailedEvaluationDoesNotMarkTheRoundEvaluated()
    {
        var round = Round(1);

        var result = Evaluate(round, RefinementOutcome.Ready);

        Assert.True(result.IsFailure);
        Assert.Null(round.EvaluatedAt);
    }
}
