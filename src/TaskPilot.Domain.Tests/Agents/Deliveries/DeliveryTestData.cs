using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Agents.Deliveries;

internal static class DeliveryTestData
{
    public static readonly DateTimeOffset Now = new(2026, 12, 27, 10, 0, 0, TimeSpan.Zero);

    public static readonly TimeSpan StaleAfter = TimeSpan.FromMinutes(14);

    public static readonly RepositoryUrl Repository = RepositoryUrl.Create("https://github.com/org/repo.git").Value;

    public static readonly BranchName WorkingBranch = BranchName.Create("feature/tp-1").Value;

    public static readonly CommitSha Base = Sha('a');

    public static readonly CommitSha Commit = Sha('b');

    public static readonly PullRequestReference PullRequest =
        PullRequestReference.Create(12, "https://github.com/org/repo/pull/12", Repository).Value;

    public static CommitSha Sha(char digit) => CommitSha.Create(new string(digit, CommitSha.Length)).Value;

    public static void Ok(Result result) => Assert.True(result.IsSuccess, result.Error.Code);

    public static AgentDelivery Pending(RepositoryLinkId? link = null, BranchName? branch = null) => AgentDelivery.Create(
        AgentRunId.New(), TaskItemId.New(), ProjectId.New(), link ?? RepositoryLinkId.New(), Repository, branch ?? WorkingBranch,
        BranchName.Create("main").Value, Base, CommitSubject.Create("TP-1", "Add retry").Value, Now).Value;

    public static AgentDelivery Pushed(RepositoryLinkId? link = null, BranchName? branch = null, DateTimeOffset? at = null)
    {
        var delivery = Pending(link, branch);
        Ok(delivery.RecordCommit(Commit, at ?? Now));
        Ok(delivery.MarkPushed(at ?? Now));
        return delivery;
    }

    /// <summary>A delivery in <paramref name="status"/>; Failed and Conflict come from Pending, nothing was pushed.</summary>
    public static AgentDelivery In(AgentDeliveryStatus status)
    {
        var delivery = status is AgentDeliveryStatus.Pushed or AgentDeliveryStatus.Delivered ? Pushed() : Pending();
        switch (status)
        {
            case AgentDeliveryStatus.Delivered: Ok(delivery.MarkDelivered(PullRequest, true, Now)); break;
            case AgentDeliveryStatus.Conflict: Ok(delivery.MarkConflict(Now)); break;
            case AgentDeliveryStatus.Failed: Ok(delivery.Fail(AgentDeliveryFailure.NetworkError, Now)); break;
            default: break;
        }

        Assert.Equal(status, delivery.Status);
        delivery.ClearDomainEvents();
        return delivery;
    }
}
