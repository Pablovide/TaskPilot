using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Retry;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tests.Agents.Handover;
using TaskPilot.Domain.Tests.Projects.Projects;
using static TaskPilot.Domain.Tests.Agents.Deliveries.DeliveryTestData;

namespace TaskPilot.Domain.Tests.Agents.Deliveries;

/// <summary>
/// C6 and C9 through the services: what a delivery does to a hand-over, to a run retry and to its own retry. The rules themselves are
/// in <see cref="AgentDeliveryRulesTests"/>.
/// </summary>
public sealed class DeliveryPreCheckTests
{
    private const string Branch = "tp-1-fix-login";

    private static readonly DateTimeOffset At = HandoverFixture.Now;

    private static readonly DateTimeOffset Stale = At + StaleAfter + TimeSpan.FromSeconds(1);

    [Fact]
    public async Task HandoverAndRunRetryAreRefusedWhileDelivering()
    {
        await AssertBothAsync(AgentErrors.DeliveryInProgress, w => w.AddDelivery());
        // The commit is on the remote and synced, the pull request is still to do.
        await AssertBothAsync(AgentErrors.DeliveryInProgress, w =>
        {
            w.AddPushed(At);
            w.Sync(At.AddSeconds(1));
        });

        // After RepositoryNotSynced, before the checks of the task.
        await AssertBothAsync(ProjectErrors.RepositoryNotSynced, w =>
        {
            w.F.RelinkWithoutSync();
            w.SetPush(true);
            w.AddDelivery();
        });
        await AssertBothAsync(AgentErrors.DeliveryInProgress, w =>
        {
            w.AddDelivery();
            Ok(w.F.Task.FlagBlocked("Waiting.", w.F.User.Actor, At));
        });
    }

    [Fact]
    public async Task HandoverAndRunRetryAreRefusedWhileSyncingTheCommit()
    {
        await AssertBothAsync(AgentErrors.DeliveredCommitNotSynced, w => w.AddDelivered(At.AddSeconds(1)));
        await AssertBothAsync(null, w =>
        {
            w.AddDelivered(At.AddSeconds(1));
            w.Sync(At.AddSeconds(2));
        });

        // Only the branch counts: another one is not touched by that push.
        var other = new World();
        other.AddDelivered(At.AddSeconds(1));
        Assert.Null(await other.HandoverAsync(branch: "another-branch"));
    }

    [Theory]
    [InlineData("sync now")]
    [InlineData("push off")]
    [InlineData("new repository")]
    public async Task AFailedSyncLeavesAWayOut(string way)
    {
        void Locked(World w)
        {
            w.AddDelivered(At.AddSeconds(1));
            w.Sync(At.AddSeconds(2), succeeds: false);
        }

        await AssertBothAsync(AgentErrors.DeliveredCommitNotSynced, Locked);
        await AssertBothAsync(null, w =>
        {
            Locked(w);
            switch (way)
            {
                case "sync now":
                    w.Sync(At.AddSeconds(3));
                    break;
                case "push off":
                    w.SetPush(false);
                    break;
                default:
                    w.F.RelinkWithoutSync();
                    w.SetPush(true);
                    // Older than the push: the commit of the old repository means nothing here.
                    w.Sync(At);
                    break;
            }
        });
    }

    [Fact]
    public async Task ANewRunWaitsForTheSyncAfterAConflict()
    {
        void Conflict(World w) => Ok(w.AddDelivery().MarkConflict(At.AddSeconds(1)));

        await AssertBothAsync(AgentErrors.DeliveredCommitNotSynced, Conflict);
        // A sync from before the conflict does not have the commit that moved the branch.
        await AssertBothAsync(AgentErrors.DeliveredCommitNotSynced, w =>
        {
            Conflict(w);
            w.Sync(At);
        });
        await AssertBothAsync(null, w =>
        {
            Conflict(w);
            w.Sync(At.AddSeconds(2));
        });
    }

    [Theory]
    [InlineData("sync now")]
    [InlineData("sync now after a lost sync")]
    [InlineData("push off")]
    [InlineData("new repository")]
    public async Task AFailedSyncAfterAConflictLeavesAWayOut(string way)
    {
        var lost = way == "sync now after a lost sync";
        void Locked(World w)
        {
            Ok(w.AddDelivery().MarkConflict(At.AddSeconds(1)));
            if (lost)
            {
                // Its message never arrived: once the state is stale, "Sync now" is accepted again.
                w.F.Project.MarkSyncQueued(w.F.Project.RepositoryLink!.Id, At.AddSeconds(1));
                Assert.True(w.F.Project.RepositoryLink.IsSyncStale(Stale.AddSeconds(1), StaleAfter));
            }
            else
            {
                w.Sync(At.AddSeconds(2), succeeds: false);
            }
        }

        await AssertBothAsync(AgentErrors.DeliveredCommitNotSynced, Locked);
        await AssertBothAsync(null, w =>
        {
            Locked(w);
            switch (way)
            {
                case "push off":
                    w.SetPush(false);
                    break;
                case "new repository":
                    w.F.RelinkWithoutSync();
                    w.SetPush(true);
                    w.Sync(At);
                    break;
                default:
                    w.Sync(At.AddSeconds(3));
                    break;
            }
        });
    }

    [Fact]
    public async Task TheRemoteDefaultBranchIsRefusedEverywhere()
    {
        // The link says main, the remote says trunk. (The Worker is in DeliveryFlowTests.)
        var known = BranchName.Create("trunk").Value;
        foreach (var branch in new[] { "main", "trunk" })
        {
            var handover = new World();
            handover.Sync(At, remoteDefault: known);
            Assert.Equal(AgentErrors.WorkingBranchIsDefault, await handover.HandoverAsync(branch: branch));

            var retry = new World();
            retry.Sync(At, remoteDefault: known);
            Assert.Equal(AgentErrors.WorkingBranchIsDefault, await retry.RetryRunAsync(branch: branch));
        }

        // Until a sync has read it, only the name of the link counts; and without agent push nothing is refused.
        Assert.Null(await new World().HandoverAsync(branch: "trunk"));
        var off = new World(push: false);
        off.Sync(At, remoteDefault: known);
        Assert.Null(await off.HandoverAsync(branch: "trunk"));
    }

    [Fact]
    public async Task OnlyTheNewestDeliveryCanBeRetried()
    {
        var w = new World();
        var (oldRun, old) = w.AddFailed();
        var (newRun, _) = w.AddFailed(createdAt: At.AddMinutes(1));

        Assert.Equal(AgentErrors.DeliveryNotRetryable, (await w.RetryDeliveryAsync(oldRun.Id)).Error);
        Assert.Equal((AgentDeliveryStatus.Failed, 1), (old.Status, old.Attempt));
        Assert.Empty(w.Messages.Deliveries);

        Ok(await w.RetryDeliveryAsync(newRun.Id));
    }

    [Fact]
    public async Task ADeadDeliveryDoesNotLockTheTask()
    {
        await AssertBothAsync(null, w => w.AddDelivery(), Stale);
        await AssertBothAsync(null, w =>
        {
            var lost = w.AddDelivery();
            for (var i = 0; i < AgentDelivery.MaxAutomaticAttempts; i++)
            {
                Ok(lost.Interrupt(At));
            }

            Assert.Equal((AgentDeliveryStatus.Failed, AgentDeliveryFailure.Interrupted), (lost.Status, lost.FailureCode));
        });
        await AssertBothAsync(null, w => Ok(w.AddDelivery().MarkConflict(At)));
        await AssertBothAsync(null, w =>
        {
            Ok(w.AddPushed(At).FailPullRequest(AgentDeliveryFailure.PullRequestRejected, At));
            w.Sync(At.AddSeconds(1));
        });
    }

    [Fact]
    public async Task TheDefaultBranchIsRefusedAtHandoverAndRetry()
    {
        var handover = new World();
        Assert.Equal(AgentErrors.WorkingBranchIsDefault, await handover.HandoverAsync(branch: "main"));
        Assert.Equal(0, handover.F.Uow.Saves);

        // A 400 of the request comes before every 409.
        Ok(handover.F.Project.Archive());
        Assert.Equal(AgentErrors.WorkingBranchIsDefault, await handover.HandoverAsync(branch: "main"));

        // Without a branch in the request the task keeps the one it has.
        var kept = new World();
        kept.WorkOn("main");
        Ok(kept.F.Task.Reassign(kept.F.User.Actor, kept.F.User.Actor, null, null, null, At));
        Assert.Equal(AgentErrors.WorkingBranchIsDefault, await kept.HandoverAsync(branch: null));

        var retry = new World();
        Assert.Equal(AgentErrors.WorkingBranchIsDefault, await retry.RetryRunAsync(branch: "main"));
        retry.F.RelinkWithoutSync();
        retry.SetPush(true);
        Assert.Equal(ProjectErrors.RepositoryNotSynced, await retry.RetryRunAsync(branch: "main"));
    }

    [Fact]
    public async Task WithPushOffHandoverAndRetryAreUnchanged()
    {
        foreach (var branch in new[] { Branch, "main" })
        {
            var handover = new World(push: false);
            handover.AddDelivery(branch: branch);
            handover.AddDelivered(At.AddSeconds(1));
            Assert.Null(await handover.HandoverAsync(branch: branch));
            Assert.Equal(0, handover.F.Deliveries.Reads);

            var retry = new World(push: false);
            retry.AddDelivery(branch: branch);
            retry.AddDelivered(At.AddSeconds(1));
            Assert.Null(await retry.RetryRunAsync(branch: branch));
            Assert.Equal(0, retry.F.Deliveries.Reads);
        }
    }

    [Fact]
    public async Task AFailedDeliveryIsRetriedWithANewMessage()
    {
        var w = new World();
        var (run, failed) = w.AddFailed();

        var retried = await w.RetryDeliveryAsync(run.Id);

        Ok(retried);
        Assert.Equal((run, failed), (retried.Value.Run, retried.Value.Delivery));
        Assert.Equal((AgentDeliveryStatus.Pending, 2, 1), (failed.Status, failed.Attempt, failed.AutomaticAttempts));
        Assert.Null(failed.FailureCode);
        Assert.Equal([new DeliverAgentRun(failed.Id, 2)], w.Messages.Deliveries);
        Assert.Equal(1, w.F.Uow.Saves);
    }

    [Fact]
    public async Task ALostSaveOfARetryIsCheckedAgain()
    {
        var w = new World();
        var (run, _) = w.AddFailed();
        w.F.Uow.NextError = TaskPilot.Domain.Common.ConcurrencyErrors.PreconditionFailed;

        // The fake does not roll back, so the second pass sees the delivery already open: exactly what another retry leaves behind.
        Assert.Equal(AgentErrors.DeliveryNotRetryable, (await w.RetryDeliveryAsync(run.Id)).Error);
    }

    [Fact]
    public async Task ConflictIsNotRetryable()
    {
        var w = new World();
        var run = w.AddFinishedRun();
        Ok(w.AddDelivery(run.Id).MarkConflict(At));

        Assert.Equal(AgentErrors.DeliveryNotRetryable, (await w.RetryDeliveryAsync(run.Id)).Error);
        // Not even later: a conflict is final.
        Assert.Equal(AgentErrors.DeliveryNotRetryable, (await w.RetryDeliveryAsync(run.Id, Stale)).Error);
        Assert.Empty(w.Messages.Deliveries);
        Assert.Equal(0, w.F.Uow.Saves);
    }

    [Fact]
    public async Task RetryOrderOfErrors()
    {
        // Everything is wrong at first; each step repairs the reason that was reported.
        var w = new World();
        var run = w.AddFinishedRun();
        var delivery = w.AddDelivery(run.Id);
        w.F.AddActiveRun();
        w.SetPush(false);
        Ok(w.F.Project.Archive());
        w.F.Access.AllowAll = false;

        Assert.Equal(TaskErrors.NotFound, (await w.RetryDeliveryAsync(AgentRunId.New())).Error);
        Assert.Equal(TaskErrors.NotFound, (await w.RetryDeliveryAsync(run.Id)).Error);
        w.F.Access.AllowAll = true;
        Assert.Equal(ProjectErrors.Archived, (await w.RetryDeliveryAsync(run.Id)).Error);
        Ok(w.F.Project.Unarchive());
        Assert.Equal(AgentErrors.DeliveryNotRetryable, (await w.RetryDeliveryAsync(run.Id)).Error);
        Ok(delivery.Fail(AgentDeliveryFailure.PermissionDenied, At));
        Assert.Equal(AgentErrors.PushNotEnabled, (await w.RetryDeliveryAsync(run.Id)).Error);
        w.SetPush(true);
        Assert.Equal(AgentErrors.RunAlreadyActive, (await w.RetryDeliveryAsync(run.Id)).Error);
        w.F.Runs.Items.RemoveAll(r => r.IsActive);
        Ok(await w.RetryDeliveryAsync(run.Id));
    }

    [Fact]
    public async Task RetryIsRefusedWhileARunIsActive()
    {
        var w = new World();
        var (run, failed) = w.AddFailed();
        w.F.AddActiveRun();

        Assert.Equal(AgentErrors.RunAlreadyActive, (await w.RetryDeliveryAsync(run.Id)).Error);
        Assert.Equal((AgentDeliveryStatus.Failed, 1), (failed.Status, failed.Attempt));
        Assert.Empty(w.Messages.Deliveries);
    }

    /// <summary>The same situation, once for a hand-over and once for a run retry: each of them changes the task.</summary>
    private static async Task AssertBothAsync(DomainError? expected, Action<World> arrange, DateTimeOffset? now = null)
    {
        var handover = new World();
        arrange(handover);
        Assert.Equal(expected, await handover.HandoverAsync(now));

        var retry = new World();
        arrange(retry);
        Assert.Equal(expected, await retry.RetryRunAsync(now));
    }

    private sealed class World
    {
        public World(bool push = true) => SetPush(push);

        public HandoverFixture F { get; } = new();

        public CollectedMessages Messages { get; } = new();

        private RepositoryLink Link => F.Project.RepositoryLink!;

        private ProjectAccessGuard Guard => new(F.Projects, F.Tasks, F.Access);

        public void SetPush(bool allowed) => Ok(F.Project.UpdateRepositoryLink(
            Link.Url, Link.DefaultBranch, RepositoryCredentialUpdate.Replace(ProjectBuilder.Secret()), Role.Admin, [], allowed));

        /// <summary>A sync that ended at <paramref name="at"/>.</summary>
        public void Sync(DateTimeOffset at, bool succeeds = true, BranchName? remoteDefault = null)
        {
            F.Project.MarkSyncStarted(Link.Id, at);
            var recorded = succeeds
                ? F.Project.RecordSyncSucceeded(Link.Id, Base, 1, [], at, remoteDefault)
                : F.Project.RecordSyncFailed(Link.Id, RepositorySyncFailure.NetworkError, at);
            Assert.Equal(SyncTransition.Applied, recorded);
        }

        public AgentDelivery AddDelivery(AgentRunId? run = null, string branch = Branch, DateTimeOffset? createdAt = null)
        {
            var delivery = AgentDelivery.Create(
                run ?? AgentRunId.New(), F.Task.Id, F.Project.Id, Link.Id, Link.Url, BranchName.Create(branch).Value, Link.DefaultBranch, Base,
                CommitSubject.Create("ALP-1", "Fix login").Value, createdAt ?? At).Value;
            F.Deliveries.Items.Add(delivery);
            return delivery;
        }

        public AgentDelivery AddPushed(DateTimeOffset at)
        {
            var delivery = AddDelivery();
            Ok(delivery.RecordCommit(Commit, at));
            Ok(delivery.MarkPushed(at));
            return delivery;
        }

        public void AddDelivered(DateTimeOffset at) => Ok(AddPushed(at).MarkDelivered(PullRequest, true, at));

        public AgentRun AddFinishedRun()
        {
            var run = F.AddActiveRun();
            Ok(run.Start(At));
            Ok(run.Fail(AgentRunReasons.Unexpected, At));
            return run;
        }

        public (AgentRun Run, AgentDelivery Delivery) AddFailed(DateTimeOffset? createdAt = null)
        {
            var run = AddFinishedRun();
            var delivery = AddDelivery(run.Id, createdAt: createdAt);
            Ok(delivery.Fail(AgentDeliveryFailure.PermissionDenied, At));
            return (run, delivery);
        }

        public void WorkOn(string branch) =>
            Ok(F.Task.Reassign(Actor.Agent(), F.User.Actor, null, "Do it.", BranchName.Create(branch).Value, At));

        public async Task<DomainError?> HandoverAsync(DateTimeOffset? now = null, string? branch = Branch)
        {
            var result = await F.Service.AssignAsync(F.Task.Id, 1, HandoverFixture.ToAgent(branch: branch), F.User, now ?? At);
            return result.IsFailure ? result.Error : null;
        }

        public async Task<DomainError?> RetryRunAsync(DateTimeOffset? now = null, string branch = Branch)
        {
            if (F.Task.Assignee is not { IsAgent: true })
            {
                WorkOn(branch);
            }

            F.Runs.Items.Clear();
            var failed = AddFinishedRun();
            var service = new RetryAgentRunService(
                Guard, F.Runs, F.Tasks, F.Providers, F.Uow, F.Dispatcher, F.Log, F.Options, F.DeliveryCheck);
            var result = await service.RetryAsync(failed.Id, null, F.User.UserId, now ?? At);
            return result.IsFailure ? result.Error : null;
        }

        public Task<Result<RetriedDelivery>> RetryDeliveryAsync(AgentRunId run, DateTimeOffset? now = null) =>
            new RetryAgentRunDeliveryService(
                Guard, F.Runs, F.Deliveries, Messages, F.Uow, FakeAgentDeliveryRepository.Timing).RetryAsync(run, now ?? At);
    }

    private sealed class CollectedMessages : IPostCommitMessages
    {
        public List<DeliverAgentRun> Deliveries { get; } = [];

        public void Add(DeliverAgentRun message) => Deliveries.Add(message);

        public void Add(SyncRepository message) => throw new NotSupportedException();

        public void Add(DeleteRepositoryClone message) => throw new NotSupportedException();

        public void Add(RunAgentRun message) => throw new NotSupportedException();
    }
}
