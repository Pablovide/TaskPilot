using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using static TaskPilot.Domain.Tests.Agents.Deliveries.DeliveryTestData;

namespace TaskPilot.Domain.Tests.Agents.Deliveries;

public sealed class AgentDeliveryTests
{
    private static readonly DateTimeOffset Later = Now.AddMinutes(1);

    public static TheoryData<AgentDeliveryStatus, AgentDeliveryStatus> EveryPair()
    {
        var data = new TheoryData<AgentDeliveryStatus, AgentDeliveryStatus>();
        foreach (var from in Enum.GetValues<AgentDeliveryStatus>())
        {
            foreach (var to in Enum.GetValues<AgentDeliveryStatus>())
            {
                data.Add(from, to);
            }
        }

        return data;
    }

    [Fact]
    public void DeliveryStartsPendingWithTheFrozenSubject()
    {
        var run = AgentRunId.New();
        var task = TaskItemId.New();
        var project = ProjectId.New();
        var link = RepositoryLinkId.New();
        var subject = CommitSubject.Create("TP-7", "Add\r\nretry").Value;

        var delivery = AgentDelivery.Create(run, task, project, link, Repository, WorkingBranch, BranchName.Create("main").Value, Base, subject, Now).Value;

        Assert.Equal((run, task, project, link), (delivery.AgentRunId, delivery.TaskItemId, delivery.ProjectId, delivery.RepositoryLinkId));
        Assert.Equal((AgentDeliveryStatus.Pending, 1, 1), (delivery.Status, delivery.Attempt, delivery.AutomaticAttempts));
        Assert.Equal("TP-7: Add retry", delivery.CommitSubject.Value);
        Assert.Equal((WorkingBranch, "main", Base), (delivery.Branch, delivery.TargetBranch.Value, delivery.BaseCommit));
        Assert.Equal((Now, Now), (delivery.CreatedAt, delivery.UpdatedAt));
        Assert.Null(delivery.CommitSha);
        Assert.Null(delivery.PushedAt);
        Assert.Null(delivery.FailureCode);
        Assert.Equal(
            new AgentDeliveryStatusChanged(delivery.Id, run, task, project, null, AgentDeliveryStatus.Pending, null, 1, Now),
            Assert.Single(delivery.DomainEvents));
    }

    [Fact]
    public void ADeliveryNeedsItsRunTaskProjectAndLink()
    {
        var target = BranchName.Create("main").Value;
        var subject = CommitSubject.Create("TP-7", "x").Value;

        Result[] results =
        [
            AgentDelivery.Create(default, TaskItemId.New(), ProjectId.New(), RepositoryLinkId.New(), Repository, WorkingBranch, target, Base, subject, Now),
            AgentDelivery.Create(AgentRunId.New(), default, ProjectId.New(), RepositoryLinkId.New(), Repository, WorkingBranch, target, Base, subject, Now),
            AgentDelivery.Create(AgentRunId.New(), TaskItemId.New(), default, RepositoryLinkId.New(), Repository, WorkingBranch, target, Base, subject, Now),
            AgentDelivery.Create(AgentRunId.New(), TaskItemId.New(), ProjectId.New(), default, Repository, WorkingBranch, target, Base, subject, Now),
        ];

        Assert.All(results, r => Assert.Equal(AgentErrors.DeliveryInvalid, r.Error));
    }

    [Fact]
    public void DeliveryFollowsPendingPushedDelivered()
    {
        var delivery = Pending();
        delivery.ClearDomainEvents();

        Ok(delivery.StartAttempt(Now));
        Assert.Equal(AgentErrors.DeliveryCommitRequired, delivery.MarkPushed(Now).Error);
        Ok(delivery.RecordCommit(Commit, Now));
        Assert.Equal((AgentDeliveryStatus.Pending, Commit), (delivery.Status, delivery.CommitSha));
        Assert.Empty(delivery.DomainEvents);
        Ok(delivery.MarkPushed(Later));
        Assert.Equal((AgentDeliveryStatus.Pushed, Later), (delivery.Status, delivery.PushedAt));
        Ok(delivery.MarkDelivered(PullRequest, hostSupportsPullRequests: true, Later.AddSeconds(5)));

        Assert.Equal(AgentDeliveryStatus.Delivered, delivery.Status);
        Assert.Equal((12, PullRequest.Url), (delivery.PullRequestNumber, delivery.PullRequestUrl));
        Assert.Equal(Later, delivery.PushedAt);
        Assert.Equal(Later.AddSeconds(5), delivery.UpdatedAt);
        Assert.Equal(
            [(AgentDeliveryStatus.Pending, AgentDeliveryStatus.Pushed), (AgentDeliveryStatus.Pushed, AgentDeliveryStatus.Delivered)],
            delivery.DomainEvents.Cast<AgentDeliveryStatusChanged>().Select(e => (e.From!.Value, e.To)));
    }

    /// <summary>
    /// Tries to reach every status from every status. Failed goes back only through a retry, to Pending when nothing was pushed (the
    /// Failed-after-a-push case is in <see cref="ManualRetryAddsAnAttemptAndResetsTheAutomaticCount"/>).
    /// </summary>
    [Theory]
    [MemberData(nameof(EveryPair))]
    public void DeliveryRefusesInvalidTransitions(AgentDeliveryStatus from, AgentDeliveryStatus to)
    {
        var allowed = (from, to) is
            (AgentDeliveryStatus.Pending, AgentDeliveryStatus.Pushed or AgentDeliveryStatus.Conflict or AgentDeliveryStatus.Failed)
            or (AgentDeliveryStatus.Pushed, AgentDeliveryStatus.Delivered or AgentDeliveryStatus.Conflict or AgentDeliveryStatus.Failed)
            or (AgentDeliveryStatus.Failed, AgentDeliveryStatus.Pending);
        var delivery = In(from);
        if (from == AgentDeliveryStatus.Pending)
        {
            Ok(delivery.RecordCommit(Commit, Now));
        }

        var before = (delivery.Status, delivery.FailureCode, delivery.Attempt, delivery.UpdatedAt, delivery.PullRequestNumber);

        var result = to switch
        {
            AgentDeliveryStatus.Pending => delivery.Retry(Later, StaleAfter),
            AgentDeliveryStatus.Pushed => delivery.MarkPushed(Later),
            AgentDeliveryStatus.Delivered => delivery.MarkDelivered(PullRequest, true, Later),
            AgentDeliveryStatus.Conflict => delivery.MarkConflict(Later),
            _ => delivery.Fail(AgentDeliveryFailure.TimedOut, Later),
        };

        Assert.Equal(allowed, result.IsSuccess);
        if (allowed)
        {
            Assert.Equal(to, delivery.Status);
            var changed = Assert.IsType<AgentDeliveryStatusChanged>(Assert.Single(delivery.DomainEvents));
            Assert.Equal((from, to, delivery.FailureCode), (changed.From, changed.To, changed.FailureCode));
        }
        else
        {
            Assert.Equal(before, (delivery.Status, delivery.FailureCode, delivery.Attempt, delivery.UpdatedAt, delivery.PullRequestNumber));
            Assert.Empty(delivery.DomainEvents);
        }
    }

    [Theory]
    [InlineData(AgentDeliveryStatus.Delivered)]
    [InlineData(AgentDeliveryStatus.Conflict)]
    [InlineData(AgentDeliveryStatus.Failed)]
    public void AFinishedDeliveryTakesNoWorkerStep(AgentDeliveryStatus status)
    {
        var delivery = In(status);

        Result[] results =
        [
            delivery.StartAttempt(Later), delivery.Interrupt(Later), delivery.RecordCommit(Commit, Later),
            delivery.FailPullRequest(AgentDeliveryFailure.RateLimited, Later),
        ];

        Assert.All(results, r => Assert.Equal(AgentErrors.DeliveryInvalidTransition, r.Error));
        Assert.Equal(status, delivery.Status);
    }

    [Fact]
    public void DeliveredWithoutPullRequestNeedsAnUnsupportedHost()
    {
        var supported = Pushed();
        Assert.Equal(AgentErrors.DeliveryPullRequestRequired, supported.MarkDelivered(null, hostSupportsPullRequests: true, Now).Error);
        Assert.Equal(AgentDeliveryStatus.Pushed, supported.Status);

        var unsupported = Pushed();
        Assert.Equal(AgentErrors.DeliveryPullRequestRequired, unsupported.MarkDelivered(PullRequest, hostSupportsPullRequests: false, Now).Error);
        Ok(unsupported.MarkDelivered(null, hostSupportsPullRequests: false, Now));
        Assert.Equal(AgentDeliveryStatus.Delivered, unsupported.Status);
        Assert.Null(unsupported.PullRequestNumber);
        Assert.Null(unsupported.PullRequestUrl);
    }

    [Fact]
    public void FailedPullRequestKeepsPushed()
    {
        var delivery = Pushed();
        delivery.ClearDomainEvents();

        Ok(delivery.FailPullRequest(AgentDeliveryFailure.PullRequestPermissionDenied, Later));

        Assert.Equal(
            (AgentDeliveryStatus.Pushed, AgentDeliveryFailure.PullRequestPermissionDenied, Commit, Now),
            (delivery.Status, delivery.FailureCode, delivery.CommitSha, delivery.PushedAt));
        var changed = Assert.IsType<AgentDeliveryStatusChanged>(Assert.Single(delivery.DomainEvents));
        Assert.Equal((AgentDeliveryStatus.Pushed, AgentDeliveryStatus.Pushed), (changed.From, changed.To));
        Assert.Equal(AgentErrors.DeliveryInvalidTransition, delivery.MarkDelivered(PullRequest, true, Later).Error);
        Assert.Equal(AgentErrors.DeliveryInvalidTransition, Pending().FailPullRequest(AgentDeliveryFailure.RateLimited, Now).Error);

        Ok(delivery.Retry(Later, StaleAfter));
        Assert.Equal((AgentDeliveryStatus.Pushed, 2), (delivery.Status, delivery.Attempt));
        Assert.Null(delivery.FailureCode);
        Ok(delivery.MarkDelivered(PullRequest, true, Later));
    }

    [Fact]
    public void AFailureCodeOfAnotherStepIsRefused()
    {
        Assert.Equal(AgentErrors.DeliveryFailureInvalid, Pending().Fail(AgentDeliveryFailure.BranchMoved, Now).Error);
        Assert.Equal(AgentErrors.DeliveryFailureInvalid, Pushed().Fail(AgentDeliveryFailure.RateLimited, Now).Error);
        Assert.Equal(AgentErrors.DeliveryFailureInvalid, Pushed().FailPullRequest(AgentDeliveryFailure.PushRejected, Now).Error);
        Assert.Equal(AgentErrors.DeliveryFailureInvalid, Pushed().FailPullRequest(AgentDeliveryFailure.BranchMoved, Now).Error);
    }

    [Fact]
    public void ConflictIsFinal()
    {
        var delivery = Pending();
        Ok(delivery.MarkConflict(Now));

        Assert.Equal((AgentDeliveryStatus.Conflict, AgentDeliveryFailure.BranchMoved), (delivery.Status, delivery.FailureCode));
        Assert.False(delivery.CanBeRetried(Now.AddYears(1), StaleAfter));
        Assert.Equal(AgentErrors.DeliveryNotRetryable, delivery.Retry(Now.AddYears(1), StaleAfter).Error);
        Assert.False(delivery.IsInProgress(Now, StaleAfter));
    }

    [Fact]
    public void ManualRetryAddsAnAttemptAndResetsTheAutomaticCount()
    {
        var delivery = Pending();
        Ok(delivery.StartAttempt(Now));
        Ok(delivery.Interrupt(Now));
        Assert.Equal((2, 2), (delivery.Attempt, delivery.AutomaticAttempts));
        Ok(delivery.StartAttempt(Now));
        Ok(delivery.Fail(AgentDeliveryFailure.PermissionDenied, Now));

        Ok(delivery.Retry(Later, StaleAfter));

        Assert.Equal((AgentDeliveryStatus.Pending, 3, 1), (delivery.Status, delivery.Attempt, delivery.AutomaticAttempts));
        Assert.Null(delivery.FailureCode);
        Assert.Null(delivery.AttemptStartedAt);
        Assert.Equal(Later, delivery.UpdatedAt);

        // A commit that is already on the remote is not pushed again.
        var pushed = Pushed();
        Ok(pushed.Fail(AgentDeliveryFailure.PushNotAllowed, Now));
        Ok(pushed.Retry(Later, StaleAfter));
        Assert.Equal((AgentDeliveryStatus.Pushed, 2), (pushed.Status, pushed.Attempt));
    }

    [Fact]
    public void ThirdInterruptedAttemptFails()
    {
        var pending = Pending();
        var pushed = Pushed();
        foreach (var delivery in new[] { pending, pushed })
        {
            for (var attempt = 1; attempt < AgentDelivery.MaxAutomaticAttempts; attempt++)
            {
                Ok(delivery.StartAttempt(Now));
                Assert.Equal(AgentErrors.DeliveryInvalidTransition, delivery.StartAttempt(Now).Error);
                Ok(delivery.Interrupt(Now));
                Assert.Null(delivery.FailureCode);
                Assert.Equal(attempt + 1, delivery.Attempt);
            }

            Ok(delivery.StartAttempt(Now));
            Ok(delivery.Interrupt(Later));
            Assert.Equal((AgentDeliveryFailure.Interrupted, 3), (delivery.FailureCode, delivery.Attempt));
        }

        Assert.Equal(AgentDeliveryStatus.Failed, pending.Status);
        Assert.Equal(AgentDeliveryStatus.Pushed, pushed.Status);
    }

    [Fact]
    public void AStaleDeliveryIsNotInProgress()
    {
        foreach (var delivery in new[] { Pending(), Pushed() })
        {
            var predicate = AgentDeliveryStaleness.Predicate(Now).Compile();
            Assert.True(delivery.IsInProgress(Now + StaleAfter, StaleAfter));
            Assert.False(delivery.CanBeRetried(Now + StaleAfter, StaleAfter));
            Assert.False(predicate(delivery));

            var after = Now + StaleAfter + TimeSpan.FromMilliseconds(1);
            Assert.False(delivery.IsInProgress(after, StaleAfter));
            Assert.True(delivery.IsStale(after, StaleAfter));
            Assert.True(delivery.CanBeRetried(after, StaleAfter));
            Assert.True(AgentDeliveryStaleness.Predicate(after - StaleAfter).Compile()(delivery));
        }

        var failed = In(AgentDeliveryStatus.Failed);
        Assert.False(failed.IsStale(Now.AddYears(1), StaleAfter));
        Assert.False(AgentDeliveryStaleness.Predicate(Now.AddYears(1)).Compile()(failed));
    }

    [Fact]
    public void TheStaleLimitCoversTheLongestAttempt()
    {
        var timing = AgentDeliveryTiming.From(pushTimeout: TimeSpan.FromSeconds(120), syncTimeout: TimeSpan.FromSeconds(300));

        Assert.Equal(TimeSpan.FromSeconds((2 * 120) + 300 + 60 + 120), timing.StaleAfter);
        Assert.Equal(TimeSpan.FromSeconds(60), timing.PullRequestLimit);
    }
}
