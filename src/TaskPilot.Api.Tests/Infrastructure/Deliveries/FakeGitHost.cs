using System.Security.Cryptography;
using System.Text;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;

namespace TaskPilot.Api.Tests.Infrastructure.Deliveries;

/// <summary>The points where a Worker can die, in the order of the flow (ADR 0168).</summary>
public enum CrashPoint
{
    BeforeTheIdIsSaved,
    AfterTheIdIsSaved,
    AfterThePush,
    AfterPushedIsSaved,
    AfterThePullRequest,
    AfterTheComment,
}

/// <summary>The process ends here: nothing of the attempt runs after it.</summary>
public sealed class WorkerDiedException : Exception
{
    public WorkerDiedException()
        : base("The worker died.")
    {
    }

    public WorkerDiedException(string message)
        : base(message)
    {
    }

    public WorkerDiedException(string message, Exception innerException)
        : base(message, innerException)
    {
    }
}

/// <summary>
/// A repository host in memory behind the ports of ADR 0164, with the behaviour their contracts promise: the same request gives the same
/// commit, a moved branch is refused, and a pull request that already names the run is left alone.
/// </summary>
internal sealed class FakeGitHost : IRepositoryWriter, IPullRequestClient, IDeliveryChangeBuilder, IRepositoryUrlPolicy
{
    public Dictionary<string, List<CommitSha>> Branches { get; } = [];

    /// <summary>The run ids that each open pull request names: the first in its body, the others in comments.</summary>
    public List<List<AgentRunId>> PullRequests { get; } = [];

    /// <summary>Every call that reached the host, by name.</summary>
    public List<string> Calls { get; } = [];

    public List<RepositoryPushRequest> PushRequests { get; } = [];

    public List<PullRequestRequest> PullRequestRequests { get; } = [];

    public CrashPoint? CrashAt { get; set; }

    public bool HasAdapter { get; set; } = true;

    public bool HostAllowed { get; set; } = true;

    public DomainError? BuildError { get; set; }

    /// <summary>How many builds fail with <see cref="BuildError"/>; every one when null.</summary>
    public int? FailedBuilds { get; set; }

    public DomainError? HeadError { get; set; }

    public DomainError? PushError { get; set; }

    public DomainError? PullRequestError { get; set; }

    /// <summary>Runs before the commit id is saved: the writer still waits for the lock of the link.</summary>
    public Action? WhileThePushWaits { get; set; }

    public Action? AfterTheIdIsSaved { get; set; }

    /// <summary>Runs while the push is on its way, after the commit is on the remote.</summary>
    public Func<CancellationToken, Task>? DuringPush { get; set; }

    public Func<CancellationToken, Task>? DuringPullRequest { get; set; }

    public int CommitsOn(string branch) => Branches.TryGetValue(branch, out var commits) ? commits.Count : 0;

    public Result EnsureAllowed(RepositoryUrl url) =>
        HostAllowed ? Result.Success() : Result.Failure(ProjectErrors.RepositoryHostNotAllowed);

    public Task<Result<IReadOnlyList<DeliveryChange>>> BuildAsync(AgentRun run, ProjectId projectId, CancellationToken cancellationToken)
    {
        Calls.Add("build");
        var fails = BuildError is not null && (FailedBuilds is not { } times || Calls.Count(c => c == "build") <= times);
        return Task.FromResult(fails && BuildError is { } error
            ? Result.Failure<IReadOnlyList<DeliveryChange>>(error)
            : Result.Success<IReadOnlyList<DeliveryChange>>([new DeliveryChange("README", EditKind.Modify, "old\n", "new\n")]));
    }

    public Task<Result<RepositoryBranchHead>> ReadHeadAsync(RepositoryPushTarget target, CancellationToken cancellationToken)
    {
        Calls.Add("head");
        return Task.FromResult(HeadError is { } error
            ? Result.Failure<RepositoryBranchHead>(error)
            : Result.Success(new RepositoryBranchHead(Head(target.Branch.Value))));
    }

    public async Task<Result<CommitSha>> PushAsync(
        RepositoryPushRequest request, Func<CommitSha, CancellationToken, Task> saveCommit, CancellationToken cancellationToken)
    {
        Calls.Add("push");
        PushRequests.Add(request);
        Crash(CrashPoint.BeforeTheIdIsSaved);
        if (PushError is { } error)
        {
            return Result.Failure<CommitSha>(error);
        }

        var text = $"{request.BaseCommit}|{request.Subject}|{request.AgentRunId}|{request.Model}|{request.CommittedAt.UtcDateTime:O}|{request.Changes[0]}";
        var commit = CommitSha.Create(Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(text)))[..CommitSha.Length]).Value;
        WhileThePushWaits?.Invoke();
        await saveCommit(commit, cancellationToken);
        AfterTheIdIsSaved?.Invoke();
        Crash(CrashPoint.AfterTheIdIsSaved);

        var branch = request.Target.Branch.Value;
        var head = Head(branch);
        if (head != commit)
        {
            if (head is not null && head != request.BaseCommit)
            {
                return Result.Failure<CommitSha>(AgentDeliveryFailures.ToError(AgentDeliveryFailure.BranchMoved));
            }

            if (!Branches.TryGetValue(branch, out var commits))
            {
                Branches.Add(branch, commits = []);
            }

            commits.Add(commit);
        }

        Crash(CrashPoint.AfterThePush);
        if (DuringPush is { } during)
        {
            await during(cancellationToken);
        }

        return Result.Success(commit);
    }

    public bool Supports(RepositoryUrl repository) => HasAdapter;

    public async Task<Result<PullRequestReference>> EnsureAsync(PullRequestRequest request, CancellationToken cancellationToken)
    {
        Crash(CrashPoint.AfterPushedIsSaved);
        Calls.Add("pull request");
        PullRequestRequests.Add(request);
        if (DuringPullRequest is { } during)
        {
            await during(cancellationToken);
        }

        if (PullRequestError is { } error)
        {
            return Result.Failure<PullRequestReference>(error);
        }

        if (PullRequests.Count == 0)
        {
            PullRequests.Add([request.AgentRunId]);
            Crash(CrashPoint.AfterThePullRequest);
        }
        else if (!PullRequests[0].Contains(request.AgentRunId))
        {
            PullRequests[0].Add(request.AgentRunId);
            Crash(CrashPoint.AfterTheComment);
        }

        return PullRequestReference.Create(12, "https://github.com/org/repo/pull/12", request.Repository);
    }

    private CommitSha? Head(string branch) => Branches.TryGetValue(branch, out var commits) && commits.Count > 0 ? commits[^1] : null;

    // Once: the worker that takes over does not die at the same point.
    private void Crash(CrashPoint point)
    {
        if (CrashAt == point)
        {
            CrashAt = null;
            throw new WorkerDiedException();
        }
    }
}
