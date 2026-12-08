using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Tasks;

namespace TaskPilot.Domain.Tests.Agents.Runs;

/// <summary>The manual analyst retry and the two round caps (F4, C9, ADR 0139).</summary>
public sealed class AnalystRetryTests
{
    private static readonly DateTimeOffset Now = AgentApiServiceFixture.Now;

    private static Task<Result<AgentRun>> Retry(AgentApiServiceFixture f) =>
        f.Queuer.QueueAsync(f.Task.Id, f.User, AgentRunTrigger.Retry, Now);

    private static void AddReadyRounds(AgentApiServiceFixture f, int count)
    {
        for (var i = 1; i <= count; i++)
        {
            f.AddRound(i, 0, true, RefinementOutcome.Ready);
        }
    }

    /// <summary>Adds a round with the limits of a retry, so it can exceed the chain cap.</summary>
    private static void AddRetryRound(AgentApiServiceFixture f)
    {
        var total = f.Rounds.Items.Count;
        var round = RefinementRound.Create(
            f.Task.Id, 0, 3, total, AnalystOptions.DefaultMaxManualRounds, true, Score.Create(5).Value, [], "Rationale.", null, Now).Value;
        Assert.True(round.Evaluate(RefinementOutcome.NeedsAnotherRound, Score.Create(5).Value, "Evaluated.", null, Now).IsSuccess);
        f.Rounds.Items.Add(round);
    }

    [Fact]
    public async Task RetryReadyRoundQueuesRetryRun()
    {
        var f = new AgentApiServiceFixture();
        AddReadyRounds(f, 1);
        var previous = f.AddActiveRun();
        Assert.True(previous.Cancel(Actor.Human(f.User), Now).IsSuccess);

        var run = (await Retry(f)).Value;

        Assert.Equal(AgentRunTrigger.Retry, run.Trigger);
        Assert.Equal(previous.Id, run.RetryOf);
        Assert.Equal((run.Id, 0), Assert.Single(f.Dispatcher.Published));
    }

    [Fact]
    public async Task RetryOpenRoundWithUnansweredQuestionsSupersedesAndQueues()
    {
        var f = new AgentApiServiceFixture();
        // The fake only accepts an update of an instance it handed out; the queuer reads the open round tracked.
        var open = f.AddRound(1);

        var result = await Retry(f);

        Assert.True(result.IsSuccess);
        Assert.Equal(RefinementOutcome.NeedsAnotherRound, open.Outcome);
        Assert.Equal(Now, open.SupersededAt);
        Assert.Null(result.Value.RetryOf);
        Assert.Equal(1, f.Uow.Saves);
    }

    [Fact]
    public async Task RetryAfterChainCapReachedQueues()
    {
        var f = new AgentApiServiceFixture();
        AddReadyRounds(f, 3);

        Assert.True((await Retry(f)).IsSuccess);
    }

    [Fact]
    public async Task RetryTotalAtMaxManualRoundsFailsMaxRoundsReached()
    {
        var f = new AgentApiServiceFixture();
        for (var i = 0; i < AnalystOptions.DefaultMaxManualRounds; i++)
        {
            AddRetryRound(f);
        }

        Assert.Equal(RefinementErrors.MaxRoundsReached, (await Retry(f)).Error);
        Assert.Equal(RefinementErrors.MaxRoundsReached, (await f.Queuer.QueueAsync(f.Task.Id, f.User, Now)).Error);
        Assert.Empty(f.Runs.Items);
    }

    [Theory]
    [InlineData(0, "Projects.Archived")]
    [InlineData(1, "Agents.ProviderNotConfigured")]
    [InlineData(2, "Tasks.InvalidTransition")]
    [InlineData(3, "Agents.RunAlreadyActive")]
    [InlineData(4, "Refinement.MaxRoundsReached")]
    public async Task RetryPreCheckOrderArchivedProviderStatusActiveRunTotal(int firstFailing, string code)
    {
        var f = new AgentApiServiceFixture();
        for (var i = 0; i < AnalystOptions.DefaultMaxManualRounds; i++)
        {
            AddRetryRound(f);
        }

        // Every check from the expected one onwards fails; the earlier ones pass.
        if (firstFailing <= 0) Assert.True(f.Project.Archive().IsSuccess);
        if (firstFailing <= 1) f.Providers.Stored = null;
        if (firstFailing <= 2) Assert.True(f.Task.FlagBlocked("waiting", Actor.Human(f.User), Now).IsSuccess);
        if (firstFailing <= 3) f.AddActiveRun();

        Assert.Equal(code, (await Retry(f)).Error.Code);
    }

    [Fact]
    public async Task NormalAnsweredOpenRoundAtMaxManualRoundsFailsMaxRoundsReached()
    {
        var f = new AgentApiServiceFixture();
        for (var i = 1; i < AnalystOptions.DefaultMaxManualRounds; i++)
        {
            AddRetryRound(f);
        }

        var total = f.Rounds.Items.Count;
        f.Rounds.Items.Add(RefinementRound.Create(
            f.Task.Id, 0, 3, total, AnalystOptions.DefaultMaxManualRounds, true, Score.Create(5).Value, [], "Rationale.", null, Now).Value);

        Assert.Equal(RefinementErrors.MaxRoundsReached, (await f.Queuer.QueueAsync(f.Task.Id, f.User, Now)).Error);
        Assert.Equal(
            RefinementErrors.MaxRoundsReached.Code, (await f.RefinementQueries.ListAsync(f.Task.Id)).Value.Analyst.Reason);
    }

    [Fact]
    public async Task RetryWithoutAnyRoundIsANormalQueue()
    {
        var f = new AgentApiServiceFixture();

        Assert.Equal(AgentRunTrigger.Normal, (await Retry(f)).Value.Trigger);
    }

    [Fact]
    public async Task NormalChainCountsFromLatestRetryRound()
    {
        var f = new AgentApiServiceFixture();
        AddReadyRounds(f, 3);
        AddRetryRound(f);
        AddRetryRound(f);

        var queued = await f.Queuer.QueueAsync(f.Task.Id, f.User, Now);
        Assert.True(queued.IsSuccess);
        Assert.True((await f.RefinementQueries.ListAsync(f.Task.Id)).IsSuccess);
        Assert.True(queued.Value.Cancel(Actor.Human(f.User), Now).IsSuccess);
        var availability = (await f.RefinementQueries.ListAsync(f.Task.Id)).Value.Analyst;
        Assert.True(availability.CanQueue);
        Assert.Equal(5, availability.RoundsUsed);
    }
}
