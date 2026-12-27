using System.Text.Json;
using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.Activity;

namespace TaskPilot.Api.Tests.Infrastructure.Deliveries;

/// <summary>The delivery in the Worker, from the message to its final state (ADR 0168), with every crash and race it survives.</summary>
public sealed class DeliveryFlowTests
{
    public enum Change
    {
        Archived,
        Unlinked,
        OtherLink,
        PushOff,
        NoCredential,
        DefaultBranchIsTheBranch,
        HostNotAllowed,
        OtherUrl,
        CredentialReplaced,
        RemoteDefaultBranchIsTheBranch,
    }

    public enum StopPoint
    {
        DuringThePush,
        DuringThePullRequest,
        PullRequestReportsAFailure,
    }

    [Fact]
    public async Task ADeliveryRunsToDelivered()
    {
        await using var h = new DeliveryHarness();
        var run = await h.SucceedRunAsync();

        await h.RunQueueAsync();

        var delivery = h.Delivery;
        Assert.Equal(["build", "push", "pull request"], h.Host.Calls);
        Assert.Equal((AgentDeliveryStatus.Delivered, 1, null), (delivery.Status, delivery.Attempt, delivery.FailureCode));
        Assert.Equal((12, new Uri("https://github.com/org/repo/pull/12")), (delivery.PullRequestNumber, delivery.PullRequestUrl));
        Assert.Equal(h.Host.Branches[DeliveryHarness.Branch].Single(), delivery.CommitSha);
        Assert.True(delivery.PushedAt < delivery.UpdatedAt);

        var push = Assert.Single(h.Host.PushRequests);
        Assert.Equal((run.Id, delivery.BaseCommit, delivery.CommitSubject), (push.AgentRunId, push.BaseCommit, push.Subject));
        Assert.Equal(run.Proposal!.CreatedAt, push.CommittedAt);
        Assert.Equal((DeliveryHarness.Branch, "main"), (push.Target.Branch.Value, push.Target.DefaultBranch.Value));

        var request = Assert.Single(h.Host.PullRequestRequests);
        Assert.Equal(("DLV-1", "Plan", run.Id, h.Task.Id), (request.TaskKey, request.Plan, request.AgentRunId, request.TaskItemId));
        Assert.Equal((DeliveryHarness.Branch, "main"), (request.SourceBranch.Value, request.TargetBranch.Value));
    }

    [Fact]
    public async Task AnUnsupportedHostEndsDeliveredWithoutAPullRequest()
    {
        await using var h = new DeliveryHarness();
        h.Host.HasAdapter = false;
        await h.SucceedRunAsync();

        await h.RunQueueAsync();

        Assert.Equal((AgentDeliveryStatus.Delivered, null, null), (h.Delivery.Status, h.Delivery.PullRequestNumber, h.Delivery.PullRequestUrl));
        Assert.DoesNotContain("pull request", h.Host.Calls);
        Assert.Equal(ActivityType.AgentChangesDelivered, Assert.Single(h.DeliveryActivity).Type);
    }

    [Theory]
    [InlineData(CrashPoint.BeforeTheIdIsSaved)]
    [InlineData(CrashPoint.AfterTheIdIsSaved)]
    [InlineData(CrashPoint.AfterThePush)]
    [InlineData(CrashPoint.AfterPushedIsSaved)]
    [InlineData(CrashPoint.AfterThePullRequest)]
    [InlineData(CrashPoint.AfterTheComment)]
    public async Task ACrashAtEveryPointEndsWithOneCommitAndOnePullRequest(CrashPoint point)
    {
        await using var h = new DeliveryHarness();
        if (point == CrashPoint.AfterTheComment)
        {
            // The pull request of an earlier run is still open, so this run adds a comment to it.
            h.Host.PullRequests.Add([AgentRunId.New()]);
        }

        h.Host.CrashAt = point;
        var run = await h.SucceedRunAsync();

        await h.RunQueueAsync();

        Assert.Null(h.Host.CrashAt); // the worker did die
        Assert.Equal((AgentDeliveryStatus.Delivered, 2), (h.Delivery.Status, h.Delivery.Attempt));
        Assert.Equal(1, h.Host.CommitsOn(DeliveryHarness.Branch));
        Assert.Equal(h.Host.Branches[DeliveryHarness.Branch][0], h.Delivery.CommitSha);
        Assert.Equal(1, Assert.Single(h.Host.PullRequests).Count(id => id == run.Id));
        Assert.Equal(ActivityType.AgentChangesDelivered, Assert.Single(h.DeliveryActivity).Type);
        Assert.Single(h.Syncs);
        // A commit that is already on the remote is found, not pushed again.
        Assert.Equal(point is CrashPoint.BeforeTheIdIsSaved or CrashPoint.AfterTheIdIsSaved ? 2 : 1, h.Host.Calls.Count(c => c == "push"));
    }

    [Fact]
    public async Task ALostMessageIsRepublishedByTheSweep()
    {
        await using var h = new DeliveryHarness();
        h.BrokerIsDown = true;
        await h.SucceedRunAsync();
        h.BrokerIsDown = false;
        Assert.Empty(h.Messages);

        Assert.Equal(new AgentDeliverySweepResult(0, 0, 0, 0, 0), await h.SweepAsync());
        h.Now += DeliveryHarness.Timing.StaleAfter;
        Assert.Equal(new AgentDeliverySweepResult(1, 1, 0, 0, 0), await h.SweepAsync());
        Assert.Equal(new AgentDeliverySweepResult(0, 0, 0, 0, 0), await h.SweepAsync());

        Assert.Equal([new DeliverAgentRun(h.Delivery.Id, 2)], h.Messages);
        await h.RunQueueAsync();
        Assert.Equal(AgentDeliveryStatus.Delivered, h.Delivery.Status);
    }

    [Fact]
    public async Task ARedeliveryOfAFinishedDeliveryDoesNothing()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        var message = h.Messages.Peek();
        await h.RunQueueAsync();
        var (calls, saves) = (h.Host.Calls.Count, h.Memory.Saves);

        Assert.Equal(AgentDeliveryHandling.Ignored, await h.HandleAsync(message));
        Assert.Equal(AgentDeliveryHandling.Unknown, await h.HandleAsync(new DeliverAgentRun(AgentDeliveryId.New(), 1)));

        Assert.Equal((calls, saves), (h.Host.Calls.Count, h.Memory.Saves));
        Assert.Empty(h.Messages);
        Assert.Single(h.DeliveryActivity);
    }

    [Fact]
    public async Task TwoDeliveriesAtOnceHaveOneWinner()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        var message = h.Messages.Dequeue();

        // Both workers have loaded the delivery; the second one saves first.
        var second = AgentDeliveryHandling.Unknown;
        h.Memory.BeforeNextSave = async () => second = await h.HandleAsync(message);
        var first = await h.HandleAsync(message);

        Assert.Equal((AgentDeliveryHandling.Ignored, AgentDeliveryHandling.Finished), (first, second));
        AssertDeliveredOnce(h);
    }

    [Fact]
    public async Task AWorkerThatLostItsAttemptWritesNothingMore()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        var message = h.Messages.Dequeue();
        h.Host.DuringPush = async _ =>
        {
            h.Host.DuringPush = null;
            h.Now += DeliveryHarness.Timing.StaleAfter;
            Assert.Equal(1, (await h.SweepAsync()).Restarted);
        };

        Assert.Equal(AgentDeliveryHandling.Ignored, await h.HandleAsync(message));

        Assert.Equal((AgentDeliveryStatus.Pending, 2), (h.Delivery.Status, h.Delivery.Attempt));
        Assert.Empty(h.Host.PullRequests);
        await h.RunQueueAsync();
        AssertDeliveredOnce(h);
    }

    [Fact]
    public async Task ThreeInterruptedAttemptsEndFailed()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();

        for (var attempt = 1; attempt <= AgentDelivery.MaxAutomaticAttempts; attempt++)
        {
            Assert.Equal((AgentDeliveryStatus.Pending, attempt), (h.Delivery.Status, h.Delivery.Attempt));
            var message = h.Messages.Dequeue();
            h.Host.CrashAt = CrashPoint.BeforeTheIdIsSaved;
            await Assert.ThrowsAsync<WorkerDiedException>(() => h.HandleAsync(message));
            Assert.Equal(
                attempt < AgentDelivery.MaxAutomaticAttempts ? AgentDeliveryHandling.Restarted : AgentDeliveryHandling.Finished,
                await h.HandleAsync(message));
        }

        Assert.Equal((AgentDeliveryStatus.Failed, AgentDeliveryFailure.Interrupted), (h.Delivery.Status, h.Delivery.FailureCode));
        Assert.Empty(h.Messages);
        Assert.Equal(ActivityType.AgentDeliveryFailed, Assert.Single(h.DeliveryActivity).Type);
    }

    [Theory]
    [InlineData(StopPoint.DuringThePush)]
    [InlineData(StopPoint.DuringThePullRequest)]
    [InlineData(StopPoint.PullRequestReportsAFailure)]
    public async Task AShutdownDoesNotFailTheDelivery(StopPoint point)
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        using var stopping = new CancellationTokenSource();
        async Task StopAsync(CancellationToken token)
        {
            await stopping.CancelAsync();
            token.ThrowIfCancellationRequested();
        }

        switch (point)
        {
            case StopPoint.DuringThePush:
                h.Host.DuringPush = StopAsync;
                break;
            case StopPoint.DuringThePullRequest:
                h.Host.DuringPullRequest = StopAsync;
                break;
            default:
                h.Host.DuringPullRequest = _ => stopping.CancelAsync();
                h.Host.PullRequestError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.PullRequestUnavailable);
                break;
        }

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => h.HandleAsync(h.Messages.Peek(), stopping.Token));

        Assert.True(h.Delivery.IsOpen);
        Assert.Empty(h.DeliveryActivity);

        // The message was never acknowledged, so the next worker gets it.
        (h.Host.DuringPush, h.Host.DuringPullRequest, h.Host.PullRequestError) = (null, null, null);
        await h.RunQueueAsync();
        AssertDeliveredOnce(h);
    }

    [Theory]
    [InlineData(Change.Archived, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.Unlinked, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.OtherLink, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.PushOff, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.NoCredential, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.DefaultBranchIsTheBranch, AgentDeliveryFailure.DefaultBranchRefused)]
    [InlineData(Change.HostNotAllowed, AgentDeliveryFailure.HostNotAllowed)]
    [InlineData(Change.OtherUrl, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.RemoteDefaultBranchIsTheBranch, AgentDeliveryFailure.DefaultBranchRefused)]
    public async Task EveryPreconditionIsCheckedAgain(Change change, AgentDeliveryFailure expected)
    {
        // Before the push: nothing reaches the host.
        await using (var h = new DeliveryHarness())
        {
            await h.SucceedRunAsync();
            Apply(h, change);
            await h.RunQueueAsync();

            Assert.Equal((AgentDeliveryStatus.Failed, expected), (h.Delivery.Status, h.Delivery.FailureCode));
            Assert.Empty(h.Host.Calls);
        }

        // During the push: no pull request, and the token is not sent again.
        await using (var h = new DeliveryHarness())
        {
            await h.SucceedRunAsync();
            h.Host.DuringPush = _ =>
            {
                Apply(h, change);
                return Task.CompletedTask;
            };
            await h.RunQueueAsync();

            Assert.Equal((AgentDeliveryStatus.Failed, expected), (h.Delivery.Status, h.Delivery.FailureCode));
            Assert.NotNull(h.Delivery.PushedAt);
            Assert.Equal(["build", "push"], h.Host.Calls);
        }
    }

    [Fact]
    public async Task PushedQueuesASync()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();

        await h.RunQueueAsync();

        Assert.Equal(SyncStatus.Queued, h.Link.SyncStatus);
        var sync = Assert.Single(h.Syncs);
        Assert.Equal((h.Project.Id, h.Link.Id), (sync.ProjectId, sync.LinkId));
        Assert.True(h.Delivery.PushedAt > h.Link.LastSyncedAt);
    }

    [Fact]
    public async Task AQueuedSyncIsUsedForThePushToo()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        h.ChangeProject(p => p.MarkSyncQueued(p.RepositoryLink!.Id, h.Tick()));

        await h.RunQueueAsync();

        Assert.Equal(AgentDeliveryStatus.Delivered, h.Delivery.Status);
        Assert.Empty(h.Syncs);
        Assert.Equal(SyncStatus.Queued, h.Link.SyncStatus);
    }

    [Fact]
    public async Task ASyncThatStartedBeforeThePushDoesNotCount()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        h.ChangeProject(p => p.MarkSyncStarted(p.RepositoryLink!.Id, h.Tick()));

        await h.RunQueueAsync();

        // A sync of its own is queued, and the result of the running one is refused as stale.
        Assert.Single(h.Syncs);
        Assert.Equal(SyncStatus.Queued, h.Link.SyncStatus);
        var late = SyncTransition.Applied;
        h.ChangeProject(p => late = p.RecordSyncSucceeded(p.RepositoryLink!.Id, h.Delivery.BaseCommit, 1, [], h.Tick()));
        Assert.Equal(SyncTransition.Stale, late);
        Assert.True(IsHandoverRefused(h));

        h.ChangeProject(p => p.MarkSyncStarted(p.RepositoryLink!.Id, h.Tick()));
        h.ChangeProject(p => p.RecordSyncSucceeded(p.RepositoryLink!.Id, h.Delivery.CommitSha!, 1, [], h.Tick()));
        Assert.False(IsHandoverRefused(h));
    }

    [Fact]
    public async Task ALostProjectRaceIsRetried()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        h.Host.DuringPush = _ =>
        {
            // Hits the save of Pushed: a sync ends between its load and its commit.
            h.Memory.BeforeNextSave = () =>
            {
                h.ChangeProject(p => p.RecordSyncFailed(p.RepositoryLink!.Id, RepositorySyncFailure.NetworkError, h.Tick()));
                return Task.CompletedTask;
            };
            return Task.CompletedTask;
        };

        await h.RunQueueAsync();

        Assert.Null(h.Memory.BeforeNextSave);
        AssertDeliveredOnce(h);
        Assert.Equal(1, h.Delivery.Attempt);
        Assert.Single(h.Syncs); // the message of the lost save was dropped with it
        Assert.Equal(SyncStatus.Queued, h.Link.SyncStatus);
    }

    [Fact]
    public async Task AConflictQueuesASync()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        MoveBranch(h);

        await h.RunQueueAsync();

        Assert.Equal((AgentDeliveryStatus.Conflict, AgentDeliveryFailure.BranchMoved), (h.Delivery.Status, h.Delivery.FailureCode));
        Assert.Equal(SyncStatus.Queued, h.Link.SyncStatus);
        var sync = Assert.Single(h.Syncs);
        Assert.Equal((h.Project.Id, h.Link.Id), (sync.ProjectId, sync.LinkId));
        Assert.Single(h.DeliveryActivity);

        // The next run waits for that sync, and only for that.
        Assert.True(IsHandoverRefused(h));
        h.ChangeProject(p => p.MarkSyncStarted(p.RepositoryLink!.Id, h.Tick()));
        h.ChangeProject(p => p.RecordSyncSucceeded(p.RepositoryLink!.Id, h.Delivery.BaseCommit, 1, [], h.Tick()));
        Assert.False(IsHandoverRefused(h));
    }

    [Fact]
    public async Task ALostProjectRaceOfAConflictIsRetried()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        MoveBranch(h);
        // The first save after the commit id is the one of the conflict.
        h.Host.AfterTheIdIsSaved = () => h.Memory.BeforeNextSave = () =>
        {
            h.ChangeProject(p => p.RecordSyncFailed(p.RepositoryLink!.Id, RepositorySyncFailure.NetworkError, h.Tick()));
            return Task.CompletedTask;
        };

        await h.RunQueueAsync();

        Assert.Null(h.Memory.BeforeNextSave);
        Assert.Equal((AgentDeliveryStatus.Conflict, 1), (h.Delivery.Status, h.Delivery.Attempt));
        Assert.Single(h.Syncs); // the message of the lost save was dropped with it
        Assert.Single(h.DeliveryActivity);
        Assert.Equal(SyncStatus.Queued, h.Link.SyncStatus);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task ADeliveryNeverFollowsTheLinkToAnotherRepository(bool pushed)
    {
        await using var h = new DeliveryHarness();
        h.Host.PushError = pushed ? null : AgentDeliveryFailures.ToError(AgentDeliveryFailure.NetworkError);
        h.Host.PullRequestError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.RateLimited);
        await h.SucceedRunAsync();
        await h.RunQueueAsync();
        Assert.Equal(pushed ? AgentDeliveryStatus.Pushed : AgentDeliveryStatus.Failed, h.Delivery.Status);
        var link = h.Link.Id;

        Apply(h, Change.OtherUrl);
        (h.Host.PushError, h.Host.PullRequestError) = (null, null);
        h.Host.Calls.Clear();

        // The same link with agent push on again, and still not the repository of this delivery.
        Assert.Equal((link, true), (h.Link.Id, h.Link.AllowAgentPush));
        var project = h.Memory.Read<Project>(h.Project.Id)!.Value.Row;
        Assert.Equal(
            AgentErrors.PushNotEnabled,
            AgentDeliveryRules.CheckRetry(project, h.Delivery, h.Delivery, false, h.Now, DeliveryHarness.Timing.StaleAfter).Error);

        // A retry that was accepted before the change.
        h.RetryByHand();
        await h.RunQueueAsync();

        Assert.Equal((AgentDeliveryStatus.Failed, AgentDeliveryFailure.PushNotAllowed), (h.Delivery.Status, h.Delivery.FailureCode));
        Assert.Empty(h.Host.Calls);
    }

    [Theory]
    [InlineData(Change.PushOff, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.NoCredential, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.CredentialReplaced, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.OtherUrl, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.Archived, AgentDeliveryFailure.PushNotAllowed)]
    [InlineData(Change.DefaultBranchIsTheBranch, AgentDeliveryFailure.DefaultBranchRefused)]
    [InlineData(Change.RemoteDefaultBranchIsTheBranch, AgentDeliveryFailure.DefaultBranchRefused)]
    public async Task AChangeWhileThePushWaitsStopsIt(Change change, AgentDeliveryFailure expected)
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        h.Host.WhileThePushWaits = () => Apply(h, change);

        await h.RunQueueAsync();

        Assert.Equal((AgentDeliveryStatus.Failed, expected), (h.Delivery.Status, h.Delivery.FailureCode));
        Assert.Null(h.Delivery.PushedAt);
        Assert.Equal(0, h.Host.CommitsOn(DeliveryHarness.Branch));
        Assert.Empty(h.Syncs);
    }

    [Fact]
    public async Task TheWriterGetsTheRemoteDefaultBranch()
    {
        await using var h = new DeliveryHarness();
        await h.SucceedRunAsync();
        var trunk = BranchName.Create("trunk").Value;
        SyncWithRemoteDefault(h, trunk);

        await h.RunQueueAsync();

        var target = Assert.Single(h.Host.PushRequests).Target;
        Assert.Equal(("main", trunk), (target.DefaultBranch.Value, target.RemoteDefaultBranch));
    }

    [Fact]
    public async Task AFailedPullRequestIsRetriedWithoutAPush()
    {
        await using var h = new DeliveryHarness();
        h.Host.PullRequestError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.RateLimited);
        await h.SucceedRunAsync();
        await h.RunQueueAsync();
        Assert.Equal((AgentDeliveryStatus.Pushed, AgentDeliveryFailure.RateLimited), (h.Delivery.Status, h.Delivery.FailureCode));
        h.Host.PullRequestError = null;
        h.Host.Calls.Clear();

        h.RetryByHand();
        await h.RunQueueAsync();

        Assert.Equal(["pull request"], h.Host.Calls);
        AssertDeliveredOnce(h);
        Assert.Single(h.Syncs);
    }

    [Fact]
    public async Task ASlowPullRequestServiceIsAFailureWithACode()
    {
        await using var h = new DeliveryHarness(timing: new AgentDeliveryTiming(TimeSpan.FromMinutes(14), TimeSpan.FromMilliseconds(50)));
        h.Host.DuringPullRequest = token => Task.Delay(Timeout.Infinite, token);
        await h.SucceedRunAsync();

        await h.RunQueueAsync();

        Assert.Equal((AgentDeliveryStatus.Pushed, AgentDeliveryFailure.PullRequestUnavailable), (h.Delivery.Status, h.Delivery.FailureCode));
    }

    [Fact]
    public async Task NoPullRequestAfterAFailedPush()
    {
        await using var h = new DeliveryHarness();
        h.Host.PushError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.PushRejected);
        await h.SucceedRunAsync();

        await h.RunQueueAsync();

        Assert.Equal((AgentDeliveryStatus.Failed, AgentDeliveryFailure.PushRejected), (h.Delivery.Status, h.Delivery.FailureCode));
        Assert.Equal(["build", "push"], h.Host.Calls);
        Assert.Empty(h.Syncs);
    }

    [Fact]
    public async Task ABaseThatIsMissingOnceIsReadAgain()
    {
        await using var once = new DeliveryHarness();
        once.Host.BuildError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.BaseNotAvailable);
        once.Host.FailedBuilds = 1;
        await once.SucceedRunAsync();
        await once.RunQueueAsync();

        AssertDeliveredOnce(once);
        Assert.Equal(1, once.Delivery.Attempt);
        Assert.Equal([AgentDeliveryService.BuildAgainDelay], once.Waits.Asked);

        await using var always = new DeliveryHarness();
        always.Host.BuildError = once.Host.BuildError;
        await always.SucceedRunAsync();
        await always.RunQueueAsync();

        Assert.Equal((AgentDeliveryStatus.Failed, AgentDeliveryFailure.BaseNotAvailable), (always.Delivery.Status, always.Delivery.FailureCode));
        Assert.Equal(["build", "build"], always.Host.Calls);

        // Any other failure of the build is final at once.
        await using var other = new DeliveryHarness();
        other.Host.BuildError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.PatchMismatch);
        await other.SucceedRunAsync();
        await other.RunQueueAsync();

        Assert.Equal(AgentDeliveryFailure.PatchMismatch, other.Delivery.FailureCode);
        Assert.Equal(["build"], other.Host.Calls);
    }

    [Fact]
    public async Task AProblemOfThisMachineIsAnInterruptedAttempt()
    {
        await using var h = new DeliveryHarness();
        h.Host.DuringPush = _ => throw new IOException("No space left on device.");
        await h.SucceedRunAsync();

        await Assert.ThrowsAsync<IOException>(() => h.HandleAsync(h.Messages.Peek()));
        Assert.True(h.Delivery.IsOpen);

        // The consumer's next pass with the same message.
        h.Host.DuringPush = null;
        await h.RunQueueAsync();
        AssertDeliveredOnce(h);
        Assert.Equal(2, h.Delivery.Attempt);
    }

    [Fact]
    public async Task OneActivityEntryPerFinalState()
    {
        await using var h = new DeliveryHarness();
        h.Host.PushError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.PermissionDenied);
        var run = await h.SucceedRunAsync();
        await h.RunQueueAsync();

        h.Host.PushError = null;
        h.Host.PullRequestError = AgentDeliveryFailures.ToError(AgentDeliveryFailure.PullRequestRejected);
        h.RetryByHand();
        await h.RunQueueAsync();

        h.Host.PullRequestError = null;
        h.RetryByHand();
        await h.RunQueueAsync();

        // The creation, both retries and the push itself write nothing.
        Assert.Equal(
            [ActivityType.AgentDeliveryFailed, ActivityType.AgentDeliveryFailed, ActivityType.AgentChangesDelivered],
            h.DeliveryActivity.Select(e => e.Type));
        Assert.All(h.DeliveryActivity, e => Assert.Contains(run.Id.Value.ToString(), e.Data, StringComparison.Ordinal));
        Assert.Contains("https://github.com/org/repo/pull/12", h.DeliveryActivity.Last().Data, StringComparison.Ordinal);

        await using var conflict = new DeliveryHarness();
        await conflict.SucceedRunAsync();
        conflict.Host.Branches[DeliveryHarness.Branch] = [CommitSha.Create(new string('f', CommitSha.Length)).Value];
        await conflict.RunQueueAsync();
        Assert.Equal((AgentDeliveryStatus.Conflict, AgentDeliveryFailure.BranchMoved), (conflict.Delivery.Status, conflict.Delivery.FailureCode));
        var entry = Assert.Single(conflict.DeliveryActivity);
        Assert.Equal(ActivityType.AgentDeliveryFailed, entry.Type);
        Assert.DoesNotContain("http", entry.Data, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task NoTokenInLogsRowsMessagesOrResponses(bool succeeds)
    {
        await using var h = new DeliveryHarness();
        if (!succeeds)
        {
            // An adapter that breaks its contract: the credential is in the code and in the text of its error.
            h.Host.PushError = DomainError.Failure($"Host.{DeliveryHarness.Cipher}", $"rejected https://x:{DeliveryHarness.Cipher}@github.com");
        }

        await h.SucceedRunAsync();
        List<DeliverAgentRun> messages = [.. h.Messages];
        await h.RunQueueAsync();

        var delivery = h.Delivery;
        Assert.Equal(succeeds ? AgentDeliveryStatus.Delivered : AgentDeliveryStatus.Failed, delivery.Status);
        Assert.Equal(succeeds ? null : AgentDeliveryFailure.Unexpected, delivery.FailureCode);
        // The canary is alive: it did reach the push.
        Assert.Equal(DeliveryHarness.Cipher, Assert.Single(h.Host.PushRequests).Target.Credential.Ciphertext);

        string[] written =
        [
            .. h.Logs.Lines,
            JsonSerializer.Serialize(delivery),
            .. h.Memory.Activity.Select(e => e.Data ?? string.Empty),
            JsonSerializer.Serialize(messages),
            JsonSerializer.Serialize(h.Syncs),
            JsonSerializer.Serialize(delivery.ToDto()),
        ];
        Assert.Contains(h.Logs.Lines, l => l.Contains(AgentDeliveryService.FinishedEvent, StringComparison.Ordinal));
        Assert.All(written, text => Assert.DoesNotContain(DeliveryHarness.Cipher, text, StringComparison.Ordinal));
    }

    private static void AssertDeliveredOnce(DeliveryHarness h)
    {
        Assert.Equal(AgentDeliveryStatus.Delivered, h.Delivery.Status);
        Assert.Equal(1, h.Host.CommitsOn(DeliveryHarness.Branch));
        Assert.Single(Assert.Single(h.Host.PullRequests));
        Assert.Equal(1, h.DeliveryActivity.Count(e => e.Type == ActivityType.AgentChangesDelivered));
    }

    private static bool IsHandoverRefused(DeliveryHarness h) => AgentDeliveryRules.CheckNewRun(
        h.Link, BranchName.Create(DeliveryHarness.Branch).Value, h.Delivery, h.Delivery, h.Now, DeliveryHarness.Timing.StaleAfter).IsFailure;

    /// <summary>A person has pushed to the working branch.</summary>
    private static void MoveBranch(DeliveryHarness h) =>
        h.Host.Branches[DeliveryHarness.Branch] = [CommitSha.Create(new string('f', CommitSha.Length)).Value];

    private static void SyncWithRemoteDefault(DeliveryHarness h, BranchName remoteDefault) => h.ChangeProject(p =>
    {
        p.MarkSyncStarted(p.RepositoryLink!.Id, h.Tick());
        p.RecordSyncSucceeded(p.RepositoryLink.Id, h.Delivery.BaseCommit, 1, [], h.Tick(), remoteDefault);
    });

    private static void Apply(DeliveryHarness h, Change change)
    {
        if (change == Change.RemoteDefaultBranchIsTheBranch)
        {
            SyncWithRemoteDefault(h, BranchName.Create(DeliveryHarness.Branch).Value);
            return;
        }

        if (change == Change.HostNotAllowed)
        {
            h.Host.HostAllowed = false;
            return;
        }

        h.ChangeProject(p =>
        {
            var link = p.RepositoryLink!;
            switch (change)
            {
                case Change.Archived:
                    DeliveryHarness.Ok(p.Archive());
                    break;
                case Change.Unlinked:
                    DeliveryHarness.Ok(p.UnlinkRepository(Role.Admin, []));
                    break;
                case Change.OtherLink:
                    DeliveryHarness.Ok(p.UnlinkRepository(Role.Admin, []));
                    DeliveryHarness.Ok(p.LinkRepository(link.Url, link.DefaultBranch, link.Credential, Role.Admin, [], allowAgentPush: true));
                    break;
                case Change.PushOff:
                    DeliveryHarness.Ok(p.UpdateRepositoryLink(link.Url, link.DefaultBranch, RepositoryCredentialUpdate.Keep, Role.Admin, [], false));
                    break;
                case Change.OtherUrl:
                    // On the same host, so the token stays; the new URL turns the switch off, and somebody turns it on again.
                    var other = RepositoryUrl.Create("https://github.com/org/other.git").Value;
                    DeliveryHarness.Ok(p.UpdateRepositoryLink(other, link.DefaultBranch, RepositoryCredentialUpdate.Keep, Role.Admin, []));
                    DeliveryHarness.Ok(p.UpdateRepositoryLink(other, link.DefaultBranch, RepositoryCredentialUpdate.Keep, Role.Admin, [], true));
                    break;
                case Change.CredentialReplaced:
                    DeliveryHarness.Ok(p.UpdateRepositoryLink(
                        link.Url, link.DefaultBranch, RepositoryCredentialUpdate.Replace(EncryptedSecret.Create("another-cipher").Value), Role.Admin, []));
                    break;
                case Change.NoCredential:
                    DeliveryHarness.Ok(p.UpdateRepositoryLink(link.Url, link.DefaultBranch, RepositoryCredentialUpdate.Clear, Role.Admin, []));
                    break;
                default:
                    DeliveryHarness.Ok(p.UpdateRepositoryLink(
                        link.Url, BranchName.Create(DeliveryHarness.Branch).Value, RepositoryCredentialUpdate.Keep, Role.Admin, []));
                    break;
            }
        });
    }
}
