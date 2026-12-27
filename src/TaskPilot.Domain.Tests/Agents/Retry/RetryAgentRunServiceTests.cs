using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Choreography;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Retry;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Activity;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskPilot.Domain.Tests.Agents.Deliveries;
using TaskPilot.Domain.Tests.Agents.Runs;
using TaskPilot.Domain.Tests.Tasks.Activity;
using TaskPilot.Domain.Tests.Tasks.Commands.Fakes;
using TaskPilot.Domain.Tests.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Agents.Retry;

/// <summary>F4, C10, C8 (ADR 0141): the retry service, its pre-check order, the choreography rule and the activity entry.</summary>
public class RetryAgentRunServiceTests
{
    private static readonly DateTimeOffset Now = AgentApiServiceFixture.Now;
    private readonly AgentApiServiceFixture _f = new();
    private readonly Actor _human;

    public RetryAgentRunServiceTests()
    {
        _human = Actor.Human(_f.User);
        var project = _f.Project;
        Ok(project.LinkRepository(
            RepositoryUrl.Create("https://github.com/octocat/Hello-World.git").Value, BranchName.Create("main").Value, null, Role.Admin, []));
        var link = project.RepositoryLink!;
        project.MarkSyncQueued(link.Id, Now);
        project.MarkSyncStarted(link.Id, Now);
        var sha = CommitSha.Create(new string('1', 40)).Value;
        project.RecordSyncSucceeded(link.Id, sha, 1, [new RepositoryBranch(link.DefaultBranch, sha, Now)], Now);
        Ok(_f.Task.PromoteManually(Score.Create(3).Value, _human, Now));
        Ok(_f.Task.Assign(_human, _human, Now));
        Ok(_f.Task.Reassign(Actor.Agent(), _human, null, "Do it.", BranchName.Create("work").Value, Now));
        _f.Task.ClearDomainEvents();
    }

    private static void Ok(Result result) => Assert.True(result.IsSuccess, result.IsFailure ? result.Error.Code : null);

    private RetryAgentRunService Service() => new(
        _f.Guard, _f.Runs, _f.Tasks, _f.Providers, _f.Uow, _f.Dispatcher, _f.Log, PipelineOptions.Default,
        new NewRunDeliveryCheck(new FakeAgentDeliveryRepository(), FakeAgentDeliveryRepository.Timing));

    private Task<Result<AgentRun>> Retry(AgentRun run, string? instruction = null) =>
        Service().RetryAsync(run.Id, instruction, _f.User, Now.AddMinutes(5));

    private AgentRun Previous(AgentRunStatus status = AgentRunStatus.Escalated, AgentRunKind kind = AgentRunKind.Pipeline)
    {
        var run = AgentRun.Queue(_f.Task.Id, kind, 4000, RunLimits.Default, _human, Now).Value;
        if (status != AgentRunStatus.Queued)
        {
            Ok(run.Start(Now));
        }

        if (status == AgentRunStatus.Escalated)
        {
            Ok(run.Escalate(EscalationKind.Blocked, AgentRunReasons.InvalidOutput, Now));
        }
        else if (status == AgentRunStatus.Succeeded)
        {
            // Only an analyst run can succeed without stages; for the pipeline the status check is the same list.
            Ok(run.Succeed(null, Now));
        }

        _f.Runs.Items.Add(run);
        return run;
    }

    // F8 root cause 3: after an escalation there was no way forward.
    [Fact]
    public async Task F8NoWayForwardAfterEscalationRegressionFailsBeforeFix()
    {
        var previous = Previous();
        Ok(_f.Task.FlagBlocked(AgentRunReasons.InvalidOutput, Actor.Agent(), Now));

        Assert.True((await Retry(previous)).IsSuccess);
    }

    [Fact]
    public async Task RetryEscalatedBlockedRunAgentSetBlockClearsBlockAndQueuesRetry()
    {
        var previous = Previous();
        Ok(_f.Task.FlagBlocked(AgentRunReasons.InvalidOutput, Actor.Agent(), Now));

        var result = await Retry(previous);

        Assert.True(result.IsSuccess);
        Assert.Null(_f.Task.Blocked);
        Assert.Single(_f.Task.DomainEvents.OfType<TaskUnblocked>());
        Assert.Equal(1, _f.Uow.Saves);
        Assert.Equal(result.Value.Id, Assert.Single(_f.Dispatcher.Published).Id);
    }

    [Fact]
    public async Task RetryHumanSetBlockFailsBlocked()
    {
        var previous = Previous();
        Ok(_f.Task.FlagBlocked("Waiting.", _human, Now));

        Assert.Equal(TaskErrors.Blocked, (await Retry(previous)).Error);
        Assert.NotNull(_f.Task.Blocked);
        Assert.Equal(0, _f.Uow.Saves);
    }

    [Fact]
    public async Task RetryNotLatestRunFailsRunNotRetryable()
    {
        var previous = Previous();
        var later = AgentRun.Queue(_f.Task.Id, AgentRunKind.Pipeline, 4000, RunLimits.Default, _human, Now.AddMinutes(1)).Value;
        _f.Runs.Items.Add(later);

        Assert.Equal(AgentErrors.RunNotRetryable, (await Retry(previous)).Error);
    }

    [Theory]
    [InlineData(AgentRunStatus.Succeeded)]
    [InlineData(AgentRunStatus.Queued)]
    [InlineData(AgentRunStatus.Running)]
    public async Task RetrySucceededOrActiveRunFailsRunNotRetryable(AgentRunStatus status)
    {
        var previous = Previous(status, status == AgentRunStatus.Succeeded ? AgentRunKind.Analyst : AgentRunKind.Pipeline);

        Assert.Equal(AgentErrors.RunNotRetryable, (await Retry(previous)).Error);
    }

    [Fact]
    public async Task RetryAnalystRunFailsRunNotRetryable()
    {
        Assert.Equal(AgentErrors.RunNotRetryable, (await Retry(Previous(kind: AgentRunKind.Analyst))).Error);
    }

    [Fact]
    public async Task RetryTaskNotAssignedToAgentFailsAgentNotAssigned()
    {
        var previous = Previous();
        Ok(_f.Task.Reassign(_human, _human, null, null, null, Now));

        Assert.Equal(TaskErrors.AgentNotAssigned, (await Retry(previous)).Error);
    }

    [Theory]
    [InlineData(SyncStatus.Queued)]
    [InlineData(SyncStatus.Syncing)]
    [InlineData(SyncStatus.Failed)]
    public async Task RetryIsAllowedWhileALaterSyncIsPendingOrFailed(SyncStatus later)
    {
        var previous = Previous();
        var link = _f.Project.RepositoryLink!;
        _f.Project.MarkSyncQueued(link.Id, Now);
        if (later != SyncStatus.Queued) _f.Project.MarkSyncStarted(link.Id, Now);
        if (later == SyncStatus.Failed) _f.Project.RecordSyncFailed(link.Id, RepositorySyncFailure.NetworkError, Now);
        Assert.Equal(later, link.SyncStatus);

        Ok(await Retry(previous));
    }

    [Fact]
    public async Task RetryBeforeAnySuccessfulSyncFailsRepositoryNotSynced()
    {
        var previous = Previous();
        Ok(_f.Project.UnlinkRepository(Role.Admin, []));
        Ok(_f.Project.LinkRepository(
            RepositoryUrl.Create("https://github.com/octocat/Hello-World.git").Value, BranchName.Create("main").Value, null, Role.Admin, []));

        Assert.Equal(ProjectErrors.RepositoryNotSynced, (await Retry(previous)).Error);
    }

    // Each case breaks one check and every later one: the earlier code must win.
    [Theory]
    [InlineData(0, "Validation.Failed")]
    [InlineData(1, "Projects.Archived")]
    [InlineData(2, "Agents.RunNotRetryable")]
    [InlineData(3, "Tasks.AgentNotAssigned")]
    [InlineData(4, "Agents.ProviderNotConfigured")]
    [InlineData(5, "Projects.RepositoryNotSynced")]
    [InlineData(6, "Tasks.InvalidTransition")]
    [InlineData(7, "Tasks.Blocked")]
    public async Task RetryPreCheckOrderFollowsC10(int first, string code)
    {
        var previous = Previous(kind: first <= 2 ? AgentRunKind.Analyst : AgentRunKind.Pipeline);
        if (first <= 7)
        {
            Ok(_f.Task.FlagBlocked("Waiting.", _human, Now));
        }

        if (first <= 6)
        {
            // The one way to Backlog that keeps the agent assigned (ADR 0158); any other fails the AgentNotAssigned check first.
            Ok(_f.Task.EscalateForMissingContext(Actor.Agent(), Now));
        }

        if (first <= 5)
        {
            Ok(_f.Project.UnlinkRepository(Role.Admin, []));
        }

        if (first <= 4)
        {
            _f.Providers.Stored = null;
        }

        if (first <= 3)
        {
            Ok(_f.Task.Reassign(_human, _human, null, null, null, Now));
        }

        if (first <= 1)
        {
            Ok(_f.Project.Archive());
        }

        var result = await Retry(previous, first == 0 ? new string('x', 4001) : null);

        Assert.Equal(code, result.Error.Code);
    }

    [Fact]
    public async Task RetryWithInstructionAddsHumanPartialSummaryRetryInstructionPrefix()
    {
        var previous = Previous();

        Assert.True((await Retry(previous, "  Use replaceFile.  ")).IsSuccess);

        var summary = Assert.Single(_f.Task.Summaries);
        Assert.Equal("Retry instruction: Use replaceFile.", summary.Body);
        Assert.Equal((_human, SummaryOutcome.Partial, (AgentRunId?)null), (summary.Author, summary.Outcome, summary.RunId));
    }

    [Fact]
    public async Task RetryInstructionOver4000FailsValidation()
    {
        var previous = Previous();

        Assert.Equal(RetryAgentRunService.InstructionTooLong, (await Retry(previous, new string('x', 4001))).Error);
        Assert.True((await Retry(previous, new string('x', 4000))).IsSuccess);
        Assert.Equal(TaskSummary.BodyMaxLength, Assert.Single(_f.Task.Summaries).Body.Length);
    }

    [Fact]
    public async Task RetryQueuesFreshRunTriggerRetryRetryOfPreviousPlannerFirst()
    {
        var previous = Previous();

        var run = (await Retry(previous)).Value;

        Assert.Equal(
            (AgentRunStatus.Queued, AgentRunTrigger.Retry, (AgentRunId?)previous.Id, (PipelineStage?)PipelineStage.Planner),
            (run.Status, run.Trigger, run.RetryOf, run.NextStage));
        Assert.Empty(run.Stages);
        Assert.Contains(run, _f.Runs.Items);
    }

    private async Task<AgentRun> StartedRetry()
    {
        var run = (await Retry(Previous())).Value;
        run.ClearDomainEvents();
        Ok(run.Start(Now.AddMinutes(6)));
        return run;
    }

    private async Task RunStartHandlers(AgentRun run)
    {
        var started = run.DomainEvents.OfType<AgentRunStatusChanged>().Single();
        var followUps = new PipelineFollowUps();
        Ok(await new ReturnToDoingOnRetry(_f.Tasks, _f.Runs, _f.Log, followUps).HandleAsync(started));
        Ok(await new StartTaskOnRunStarted(_f.Tasks, _f.Log, followUps).HandleAsync(started));
    }

    [Fact]
    public async Task ChoreographyReturnToDoingOnRetryReviewTaskMovesToDoing()
    {
        Ok(_f.Task.StartDoing(_human, Now));
        Ok(_f.Task.SendToReview(_human, Now));
        var run = await StartedRetry();

        await RunStartHandlers(run);

        Assert.Equal(TaskStatus.Doing, _f.Task.Status);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ChoreographyRetryOnToDoStartsDoingOnDoingNoMove(bool doing)
    {
        if (doing)
        {
            Ok(_f.Task.StartDoing(_human, Now));
        }

        var run = await StartedRetry();
        _f.Task.ClearDomainEvents();

        await RunStartHandlers(run);

        Assert.Equal(TaskStatus.Doing, _f.Task.Status);
        Assert.Equal(doing ? 0 : 1, _f.Task.DomainEvents.OfType<TaskStatusChanged>().Count());
    }

    // 9b F1: the tester loop limit follows the same task choreography as the reviewer one.
    [Fact]
    public async Task TestLoopLimitFlagsTheTaskBlockedAndCanBeRetried()
    {
        Ok(_f.Task.StartDoing(_human, Now));
        var run = AgentRun.Queue(
            _f.Task.Id, AgentRunKind.Pipeline, 100_000, RunLimits.Create(profile: PipelineProfile.Full).Value, _human, Now).Value;
        Ok(run.Start(Now));
        RunTestData.Pass(run, PipelineStage.Planner, PipelineStage.Architect, PipelineStage.Implementer, PipelineStage.Reviewer);
        for (var bounce = 1; bounce <= 3; bounce++)
        {
            Ok(RunTestData.Record(run, PipelineStage.Tester, StageOutcome.Bounce));
            RunTestData.Pass(run, PipelineStage.Implementer, PipelineStage.Reviewer);
        }

        Ok(RunTestData.Record(run, PipelineStage.Tester, StageOutcome.Bounce));
        Assert.Equal(EscalationKind.TestLoopLimit, run.EscalationKind);
        _f.Runs.Items.Add(run);

        Ok(await new FlagTaskBlockedOnRunEscalated(_f.Tasks, _f.Runs, _f.Log, new PipelineFollowUps())
            .HandleAsync(run.DomainEvents.OfType<AgentRunStatusChanged>().Last()));

        Assert.Equal("The tester bounced more than 3 times.", _f.Task.Blocked!.Text);
        Assert.True(_f.Task.Blocked.SetByAgent);
        Assert.Equal(Actor.Agent(), _f.Task.Assignee);
        Assert.Equal(TaskStatus.Doing, _f.Task.Status);

        var retry = await Retry(run);

        Ok(retry);
        Assert.Null(_f.Task.Blocked);
        Assert.Equal((AgentRunTrigger.Retry, run.Id), (retry.Value.Trigger, retry.Value.RetryOf!.Value));
    }

    [Fact]
    public async Task ActivityAnalystRetryWithoutPreviousRunOmitsPreviousRunId()
    {
        var run = AgentRun.Queue(
            _f.Task.Id, AgentRunKind.Analyst, 4000, RunLimits.Default, _human, Now, AgentRunTrigger.Retry).Value;
        var activity = new FakeActivityEntryRepository();

        Ok(await new AgentRunQueuedActivityHandler(activity).HandleAsync(run.DomainEvents.OfType<AgentRunQueued>().Single()));

        var entry = Assert.Single(activity.Entries);
        Assert.Equal(ActivityType.AgentRunRetried, entry.Type);
        Assert.Equal($"{{\"v\":1,\"runId\":\"{run.Id.Value}\",\"kind\":\"Analyst\"}}", entry.Data);
    }

    [Fact]
    public async Task ActivityRetryRunProducesAgentRunRetried()
    {
        var previous = Previous();
        var run = (await Retry(previous)).Value;
        var queued = run.DomainEvents.OfType<AgentRunQueued>().Single();
        var activity = new FakeActivityEntryRepository();

        Ok(await new AgentRunQueuedActivityHandler(activity).HandleAsync(queued));
        Ok(await new AgentHandoverActivityHandler(activity, _f.Tasks, new FakeUserRepository()).HandleAsync(queued));

        var entry = Assert.Single(activity.Entries);
        Assert.Equal((ActivityType.AgentRunRetried, _human), (entry.Type, entry.Actor));
        Assert.Equal($"{{\"v\":1,\"runId\":\"{run.Id.Value}\",\"kind\":\"Pipeline\",\"previousRunId\":\"{previous.Id.Value}\"}}", entry.Data);
    }
}
