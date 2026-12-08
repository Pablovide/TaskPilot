using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>ADR 0138: run trigger, analyst round caps and supersede, new options.</summary>
public class ManualRetryDomainTests
{
    private static readonly DateTimeOffset Now = new(2026, 1, 1, 12, 0, 0, TimeSpan.Zero);

    [Fact]
    public void QueueRetryTriggerPipelineWithoutRetryOfFails() =>
        Assert.Equal(AgentErrors.RunNotRetryable, Queue(AgentRunKind.Pipeline, AgentRunTrigger.Retry, null).Error);

    [Fact]
    public void QueueNormalTriggerWithRetryOfFails() =>
        Assert.Equal(AgentErrors.RunNotRetryable, Queue(AgentRunKind.Pipeline, AgentRunTrigger.Normal, AgentRunId.New()).Error);

    [Fact]
    public void QueueRetryTriggerAnalystWithoutRetryOfSucceeds() =>
        Assert.True(Queue(AgentRunKind.Analyst, AgentRunTrigger.Retry, null).IsSuccess);

    [Fact]
    public void QueueRetryTriggerRaisesAgentRunQueuedWithTriggerAndRetryOf()
    {
        var previous = AgentRunId.New();

        var run = Queue(AgentRunKind.Pipeline, AgentRunTrigger.Retry, previous).Value;

        var queued = Assert.IsType<AgentRunQueued>(Assert.Single(run.DomainEvents));
        Assert.Equal((AgentRunTrigger.Retry, previous), (queued.Trigger, queued.RetryOf));
        Assert.Equal((AgentRunTrigger.Retry, previous), (run.Trigger, run.RetryOf));
    }

    [Fact]
    public void RecordFailureDetailCapsTheTextAndNeedsAStartedRun()
    {
        var run = Queue(AgentRunKind.Pipeline, AgentRunTrigger.Normal, null).Value;
        Assert.Equal(AgentErrors.NotRunning, run.RecordFailureDetail("early").Error);
        Assert.True(run.Start(Now).IsSuccess);
        Assert.True(run.Fail("reason", Now).IsSuccess);

        Assert.True(run.RecordFailureDetail(new string('x', 600)).IsSuccess);

        Assert.Equal(AgentRun.FailureDetailMaxLength, run.FailureDetail!.Length);
    }

    [Fact]
    public void SupersedeOpenRoundSetsNeedsAnotherRoundAndSupersededAt()
    {
        var round = Round(0, 0, false).Value;

        Assert.True(round.Supersede(Now).IsSuccess);

        Assert.Equal(RefinementOutcome.NeedsAnotherRound, round.Outcome);
        Assert.Equal(Now, round.SupersededAt);
        Assert.Empty(round.DomainEvents);
    }

    [Fact]
    public void SupersedeNotOpenFailsNotOpen()
    {
        var round = Round(0, 0, false).Value;
        Assert.True(round.Supersede(Now).IsSuccess);

        Assert.Equal(RefinementErrors.NotOpen, round.Supersede(Now.AddMinutes(1)).Error);
        Assert.Equal(Now, round.SupersededAt);
    }

    [Fact]
    public void CreateNormalRoundChainAtMaxRoundsFailsMaxRoundsReached() =>
        Assert.Equal(RefinementErrors.MaxRoundsReached, Round(3, 4, false).Error);

    [Fact]
    public void CreateRetryRoundChainAtMaxRoundsSucceedsStartedByRetry()
    {
        var round = Round(3, 4, true).Value;

        Assert.True(round.StartedByRetry);
        Assert.Equal(5, round.RoundNumber);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void CreateAnyRoundTotalAtMaxManualRoundsFailsMaxRoundsReached(bool retry) =>
        Assert.Equal(RefinementErrors.MaxRoundsReached, Round(0, 10, retry).Error);

    [Theory]
    [InlineData(3, 2, false)]
    [InlineData(3, 3, true)]
    [InlineData(3, 10, true)]
    [InlineData(3, 51, false)]
    public void AnalystOptionsMaxManualRoundsBelowMaxRoundsInvalid(int maxRounds, int maxManual, bool valid) =>
        Assert.Equal(valid, new AnalystOptions { MaxRounds = maxRounds, MaxManualRounds = maxManual }.Validate().Count == 0);

    [Fact]
    public void PipelineOptionsWholeFileMaxBytesAndImplementerTimeoutValidated()
    {
        Assert.Equal((8192, 600), (PipelineOptions.Default.WholeFileMaxBytes, PipelineOptions.Default.ImplementerTimeoutSeconds));
        Assert.Single((PipelineOptions.Default with { WholeFileMaxBytes = 0 }).Validate());
        Assert.Single((PipelineOptions.Default with { ImplementerTimeoutSeconds = 0 }).Validate());
    }

    [Fact]
    public void AgentErrorsRunNotRetryableIsConflict()
    {
        Assert.Equal("Agents.RunNotRetryable", AgentErrors.RunNotRetryable.Code);
        Assert.Equal(ErrorType.Conflict, AgentErrors.RunNotRetryable.Type);
    }

    private static Result<AgentRun> Queue(AgentRunKind kind, AgentRunTrigger trigger, AgentRunId? retryOf) =>
        AgentRun.Queue(TaskItemId.New(), kind, 1000, RunLimits.Default, Actor.Human(UserId.New()), Now, trigger, retryOf);

    private static Result<RefinementRound> Round(int chain, int total, bool retry) =>
        RefinementRound.Create(
            TaskItemId.New(), chain, 3, total, 10, retry, Score.Create(5).Value, [], "Rationale.", AgentRunId.New(), Now);
}
