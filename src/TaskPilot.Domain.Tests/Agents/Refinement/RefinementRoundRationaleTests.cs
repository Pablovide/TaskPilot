using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Refinement.RefinementTestData;

namespace TaskPilot.Domain.Tests.Agents.Refinement;

/// <summary>3.6 C7: the analyst's rationale, the producing and evaluating runs, and the re-evaluated proposal.</summary>
public sealed class RefinementRoundRationaleTests
{
    private static Result<RefinementRound> CreateWith(string? rationale, AgentRunId? run = null) =>
        RefinementRound.Create(TaskItemId.New(), 0, 3, 0, TaskPilot.Domain.Agents.Runs.AnalystOptions.DefaultMaxManualRounds, false, ScoreOf(5), [Draft()], rationale!, run, Now);

    [Fact]
    public void CreateStoresTheTrimmedRationaleAndTheProducingRun()
    {
        var run = AgentRunId.New();

        var round = CreateWith("  Needs one API decision.  ", run).Value;

        Assert.Equal("Needs one API decision.", round.Rationale);
        Assert.Equal(run, round.ProducedByRunId);
        Assert.Null(round.EvaluationRationale);
        Assert.Null(round.EvaluatedByRunId);
    }

    [Fact]
    public void CreateWithoutARunIsAllowedForSeededRounds()
    {
        var round = CreateWith("Seeded.", null).Value;

        Assert.Null(round.ProducedByRunId);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void CreateFailsWithoutARationale(string? rationale)
    {
        Assert.Equal(RefinementErrors.RationaleRequired, CreateWith(rationale).Error);
    }

    [Fact]
    public void CreateAcceptsUpTo2000CharactersAfterTrimming()
    {
        Assert.True(CreateWith(" " + new string('r', RefinementRound.RationaleMaxLength) + " ").IsSuccess);
        Assert.Equal(RefinementErrors.RationaleRequired, CreateWith(new string('r', RefinementRound.RationaleMaxLength + 1)).Error);
        Assert.True(CreateWith("r").IsSuccess);
    }

    [Fact]
    public void EvaluateReadySetsTheNewProposalAsConfirmedAndRecordsRationaleAndRun()
    {
        var round = Round(questions: 1, proposed: 5);
        AnswerAll(round);
        var run = AgentRunId.New();

        Ok(round.Evaluate(RefinementOutcome.Ready, ScoreOf(8), "  Clear now. ", run, Now));

        Assert.Equal(ScoreOf(8), round.ProposedScore);
        Assert.Equal(ScoreOf(8), round.ConfirmedScore);
        Assert.Equal("Clear now.", round.EvaluationRationale);
        Assert.Equal(run, round.EvaluatedByRunId);
        Assert.Equal(Rationale, round.Rationale);
    }

    [Fact]
    public void EvaluateNeedsAnotherRoundUpdatesTheProposalAndKeepsConfirmedNull()
    {
        var round = Round(questions: 1, proposed: 5);
        AnswerAll(round);

        Ok(round.Evaluate(RefinementOutcome.NeedsAnotherRound, ScoreOf(13), "Still unclear.", AgentRunId.New(), Now));

        Assert.Equal(ScoreOf(13), round.ProposedScore);
        Assert.Null(round.ConfirmedScore);
        Assert.Equal("Still unclear.", round.EvaluationRationale);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    public void EvaluateFailsWithoutARationaleAndLeavesTheRoundOpen(string rationale)
    {
        var round = Round(questions: 0);

        var result = round.Evaluate(RefinementOutcome.Ready, ScoreOf(3), rationale, AgentRunId.New(), Now);

        Assert.Equal(RefinementErrors.RationaleRequired, result.Error);
        Assert.Equal(RefinementOutcome.Open, round.Outcome);
        Assert.Null(round.EvaluationRationale);
        Assert.Empty(round.DomainEvents);
    }

    [Fact]
    public void EvaluateFailsWithARationaleOver2000Characters()
    {
        var round = Round(questions: 0);

        var result = round.Evaluate(
            RefinementOutcome.Ready, ScoreOf(3), new string('x', RefinementRound.RationaleMaxLength + 1), null, Now);

        Assert.Equal(RefinementErrors.RationaleRequired, result.Error);
    }

    [Fact]
    public void EvaluateFailsWithoutAProposedScore()
    {
        var round = Round(questions: 0, proposed: 5);

        var result = round.Evaluate(RefinementOutcome.Ready, default, "Ok.", AgentRunId.New(), Now);

        Assert.Equal(RefinementErrors.ScoreRequired, result.Error);
        Assert.Equal(ScoreOf(5), round.ProposedScore);
        Assert.Equal(RefinementOutcome.Open, round.Outcome);
    }

    [Fact]
    public void TheEvaluatedEventCarriesRoundNumberScoresAndQuestionCount()
    {
        var round = Round(questions: 2, proposed: 3);
        AnswerAll(round);

        Ok(round.Evaluate(RefinementOutcome.Ready, ScoreOf(5), "Ok.", AgentRunId.New(), Now));

        var raised = Assert.IsType<RefinementRoundEvaluated>(Assert.Single(round.DomainEvents));
        Assert.Equal(round.Id, raised.RoundId);
        Assert.Equal(round.TaskItemId, raised.TaskItemId);
        Assert.Equal(1, raised.RoundNumber);
        Assert.Equal(RefinementOutcome.Ready, raised.Outcome);
        Assert.Equal(ScoreOf(5), raised.ProposedScore);
        Assert.Equal(ScoreOf(5), raised.ConfirmedScore);
        Assert.Equal(2, raised.QuestionCount);
        Assert.Equal(Actor.Agent(), raised.Actor);
        Assert.Equal(Now, raised.OccurredAt);
    }

    [Fact]
    public void TheEventOfANeedsAnotherRoundHasNoConfirmedScore()
    {
        var round = Round(questions: 0);

        Ok(round.Evaluate(RefinementOutcome.NeedsAnotherRound, ScoreOf(8), "More.", null, Now));

        var raised = Assert.IsType<RefinementRoundEvaluated>(Assert.Single(round.DomainEvents));
        Assert.Null(raised.ConfirmedScore);
        Assert.Equal(ScoreOf(8), raised.ProposedScore);
        Assert.Equal(0, raised.QuestionCount);
    }

    [Fact]
    public void AHumanCanStillOverrideTheConfirmedScoreOfAReEvaluatedRound()
    {
        var round = Round(questions: 0, proposed: 3);
        Ok(round.Evaluate(RefinementOutcome.Ready, ScoreOf(5), "Ok.", null, Now));

        Ok(round.ConfirmScore(ScoreOf(2), UserId.New()));

        Assert.Equal(ScoreOf(2), round.ConfirmedScore);
        Assert.Equal(ScoreOf(5), round.ProposedScore);
    }
}
