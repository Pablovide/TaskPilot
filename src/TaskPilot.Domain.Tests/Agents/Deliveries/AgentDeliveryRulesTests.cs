using TaskPilot.Domain.Agents;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tests.Agents.Runs;
using TaskPilot.Domain.Tests.Projects.Projects;
using static TaskPilot.Domain.Tests.Agents.Deliveries.DeliveryTestData;

namespace TaskPilot.Domain.Tests.Agents.Deliveries;

public sealed class AgentDeliveryRulesTests
{
    private static Project Linked(bool push, DateTimeOffset? syncedAt = null)
    {
        var project = ProjectBuilder.NewProject();
        Ok(project.LinkRepository(ProjectBuilder.Url(), ProjectBuilder.Branch(), ProjectBuilder.Secret(), Role.Admin, [], push));
        if (syncedAt is { } at)
        {
            Sync(project, at);
        }

        return project;
    }

    private static void Sync(Project project, DateTimeOffset at)
    {
        var link = project.RepositoryLink!.Id;
        project.MarkSyncStarted(link, at);
        project.RecordSyncSucceeded(link, Base, 1, [], at);
    }

    private static Result Check(Project project, AgentDelivery? ofTask, AgentDelivery? push, BranchName? branch = null, DateTimeOffset? now = null) =>
        AgentDeliveryRules.CheckNewRun(project.RepositoryLink, branch ?? WorkingBranch, ofTask, push, now ?? Now, StaleAfter);

    [Fact]
    public void TheDefaultBranchIsRefusedOnlyWithPushEnabled()
    {
        var main = ProjectBuilder.Branch();

        Assert.Equal(AgentErrors.WorkingBranchIsDefault, AgentDeliveryRules.CheckBranch(Linked(push: true).RepositoryLink, main).Error);
        Assert.Equal(ErrorType.Validation, AgentErrors.WorkingBranchIsDefault.Type);
        Ok(AgentDeliveryRules.CheckBranch(Linked(push: false).RepositoryLink, main));
        Ok(AgentDeliveryRules.CheckBranch(null, main));

        // Compared exactly: Git branch names are case-sensitive.
        Ok(AgentDeliveryRules.CheckBranch(Linked(push: true).RepositoryLink, ProjectBuilder.Branch("Main")));
        Ok(AgentDeliveryRules.CheckBranch(Linked(push: true).RepositoryLink, null));
    }

    [Fact]
    public void HandoverIsRefusedWhileADeliveryIsInProgress()
    {
        var project = Linked(push: true, syncedAt: Now);
        var link = project.RepositoryLink!.Id;
        var pending = Pending(link);

        Assert.Equal(AgentErrors.DeliveryInProgress, Check(project, pending, null).Error);
        // The task may ask for another branch: its own delivery still has to finish.
        Assert.Equal(AgentErrors.DeliveryInProgress, Check(project, pending, null, ProjectBuilder.Branch("other")).Error);
        Assert.Equal(AgentErrors.DeliveryInProgress, Check(project, Pushed(link), null).Error);

        Ok(Check(project, pending, null, now: Now + StaleAfter + TimeSpan.FromSeconds(1)));
        Ok(Check(project, Pending(RepositoryLinkId.New()), null));
        Ok(Check(project, null, null));

        var pullRequestFailed = Pushed(link);
        Ok(pullRequestFailed.FailPullRequest(AgentDeliveryFailure.RateLimited, Now));
        Ok(Check(project, pullRequestFailed, pullRequestFailed));
    }

    [Fact]
    public void HandoverIsRefusedWhileThePushedCommitIsNotSynced()
    {
        var project = Linked(push: true, syncedAt: Now);
        var link = project.RepositoryLink!.Id;
        var push = Pushed(link, at: Now.AddSeconds(5));
        Ok(push.MarkDelivered(PullRequest, true, Now.AddSeconds(6)));

        // Whatever task pushed it: the branch is what counts.
        Assert.Equal(AgentErrors.DeliveredCommitNotSynced, Check(project, null, push).Error);
        Assert.Equal("The repository is syncing the last agent commit.", AgentErrors.DeliveredCommitNotSynced.Description);
        Assert.Equal(AgentErrors.DeliveredCommitNotSynced, Check(Relinked(link), null, push).Error);

        Sync(project, Now.AddSeconds(10));
        Ok(Check(project, null, push));

        // A link that never had a successful sync is refused earlier (Projects.RepositoryNotSynced), but not let through here either.
        Project Relinked(RepositoryLinkId id)
        {
            Assert.Equal(id, project.RepositoryLink!.Id);
            Ok(project.UpdateRepositoryLink(ProjectBuilder.Url("https://github.com/org/moved"), ProjectBuilder.Branch(), RepositoryCredentialUpdate.Keep, Role.Admin, []));
            Ok(project.UpdateRepositoryLink(ProjectBuilder.Url("https://github.com/org/moved"), ProjectBuilder.Branch(), RepositoryCredentialUpdate.Keep, Role.Admin, [], true));
            Assert.Null(project.RepositoryLink.LastSyncedAt);
            return project;
        }
    }

    [Fact]
    public void AnotherBranchIsNotRefused()
    {
        var project = Linked(push: true, syncedAt: Now);
        var push = Pushed(project.RepositoryLink!.Id, at: Now.AddSeconds(5));

        Assert.True(Check(project, null, push).IsFailure);
        Ok(Check(project, null, push, ProjectBuilder.Branch("feature/tp-2")));
        Ok(Check(project, null, push, ProjectBuilder.Branch("Feature/tp-1")));
        Ok(Check(project, null, Pushed(RepositoryLinkId.New(), at: Now.AddSeconds(5))));
    }

    [Fact]
    public void NothingIsRefusedWithPushDisabled()
    {
        var project = Linked(push: false, syncedAt: Now);
        var link = project.RepositoryLink!.Id;

        Ok(Check(project, Pending(link), Pushed(link, at: Now.AddSeconds(5))));
        Ok(AgentDeliveryRules.CheckNewRun(null, WorkingBranch, Pending(link), Pushed(link), Now, StaleAfter));
    }

    [Fact]
    public void ADeliveryRetryIsCheckedInTheContractOrder()
    {
        var project = Linked(push: true);
        var link = project.RepositoryLink!.Id;
        var failed = Pending(link);
        Ok(failed.Fail(AgentDeliveryFailure.NetworkError, Now));

        Ok(AgentDeliveryRules.CheckRetry(project, failed, failed, false, Now, StaleAfter));
        Assert.Equal(AgentErrors.RunAlreadyActive, AgentDeliveryRules.CheckRetry(project, failed, failed, true, Now, StaleAfter).Error);

        var pushOff = Linked(push: false);
        Assert.Equal(AgentErrors.PushNotEnabled, AgentDeliveryRules.CheckRetry(pushOff, failed, failed, true, Now, StaleAfter).Error);
        Assert.Equal(AgentErrors.PushNotEnabled, AgentDeliveryRules.CheckRetry(Linked(push: true), failed, failed, false, Now, StaleAfter).Error);
        Assert.Equal(AgentErrors.PushNotEnabled, AgentDeliveryRules.CheckRetry(ProjectBuilder.NewProject(), failed, failed, false, Now, StaleAfter).Error);

        AgentDelivery?[] notRetryable = [null, Pending(link), Pushed(link), In(AgentDeliveryStatus.Delivered), In(AgentDeliveryStatus.Conflict)];
        Assert.All(notRetryable, d => Assert.Equal(
            AgentErrors.DeliveryNotRetryable, AgentDeliveryRules.CheckRetry(pushOff, d, d, true, Now, StaleAfter).Error));
        var stale = Pending(link);
        Ok(AgentDeliveryRules.CheckRetry(project, stale, stale, false, Now + StaleAfter + TimeSpan.FromSeconds(1), StaleAfter));

        Ok(project.Archive());
        Assert.Equal(ProjectErrors.Archived, AgentDeliveryRules.CheckRetry(project, null, null, true, Now, StaleAfter).Error);
    }

    [Fact]
    public void OnlyASucceededPipelineRunOfAnOpenProjectWithPushEnabledIsDelivered()
    {
        var run = RunTestData.CompletedPipeline();
        var project = Linked(push: true);
        Assert.False(AgentDeliveryRules.ShouldDeliver(run, project));

        Ok(run.Succeed(RunTestData.Proposal(), RunTestData.Now));
        Assert.True(AgentDeliveryRules.ShouldDeliver(run, project));
        Assert.False(AgentDeliveryRules.ShouldDeliver(run, Linked(push: false)));
        Assert.False(AgentDeliveryRules.ShouldDeliver(run, ProjectBuilder.NewProject()));
        Assert.False(AgentDeliveryRules.ShouldDeliver(RunTestData.Running(AgentRunKind.Analyst), project));

        Ok(project.Archive());
        Assert.False(AgentDeliveryRules.ShouldDeliver(run, project));
    }
}
