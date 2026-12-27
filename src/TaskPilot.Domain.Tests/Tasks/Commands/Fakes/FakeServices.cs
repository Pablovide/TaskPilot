using TaskPilot.Domain.Common;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks.Queries;

namespace TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

internal sealed class FakeCommandAgentRunRepository : IAgentRunRepository
{
    public IReadOnlyList<AgentRun> Active { get; set; } = [];
    public int ActiveLookups { get; private set; }
    public Task<AgentRun?> GetByIdAsync(AgentRunId id, CancellationToken cancellationToken = default) => Task.FromResult<AgentRun?>(null);
    public Task AddAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task UpdateAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task RemoveAsync(AgentRun run, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task<IReadOnlyList<AgentRun>> GetActiveByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default)
    {
        ActiveLookups++;
        return Task.FromResult(Active);
    }
    public Task<IReadOnlyList<AgentRun>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AgentRun>>([]);
    public Task<IReadOnlyList<AgentRun>> GetStaleAsync(DateTimeOffset queuedBefore, DateTimeOffset heartbeatBefore, int max, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<AgentRun>>([]);
}

/// <summary>
/// <see cref="IProjectAccessService"/> fake. Knobs: <see cref="AllowAll"/> (default true) answers yes for every project and
/// user; <see cref="DeniedProjects"/> always answers no for the listed projects (current user); <see cref="UserAccess"/>
/// lists the (project, user) pairs <c>CanUserAccessAsync</c> accepts when <see cref="AllowAll"/> is false.
/// </summary>
internal sealed class FakeProjectAccessService : IProjectAccessService
{
    public bool AllowAll { get; set; } = true;

    public HashSet<ProjectId> DeniedProjects { get; } = [];

    public HashSet<(ProjectId Project, UserId User)> UserAccess { get; } = [];

    public Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken cancellationToken = default) =>
        Task.FromResult(AllowAll && !DeniedProjects.Contains(projectId));

    public Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken cancellationToken = default) =>
        Task.FromResult(AllowAll || UserAccess.Contains((projectId, userId)));
}

/// <summary>
/// <see cref="ITaskReadStore"/> fake. Knobs: <see cref="Tasks"/> (by task id) and <see cref="Comments"/> are the data;
/// <see cref="IsVisible"/> decides visibility per (task, user, isAdmin) and defaults to visible; hidden or missing data answers
/// <c>null</c> exactly like the real store. Every call is recorded in <see cref="Calls"/>.
/// </summary>
internal sealed class FakeTaskReadStore : ITaskReadStore
{
    public Dictionary<Guid, TaskDetailReadModel> Tasks { get; } = [];

    public List<CommentReadModel> Comments { get; } = [];

    public Func<Guid, Guid, bool, bool> IsVisible { get; set; } = (_, _, _) => true;

    public List<string> Calls { get; } = [];

    public Task<TaskDetailReadModel?> GetAsync(Guid taskId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(GetAsync));
        return Task.FromResult(IsVisible(taskId, userId, isAdmin) ? Tasks.GetValueOrDefault(taskId) : null);
    }

    public Task<IReadOnlyList<CommentReadModel>?> ListCommentsAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(ListCommentsAsync));
        if (!IsVisible(taskId, userId, isAdmin))
        {
            return Task.FromResult<IReadOnlyList<CommentReadModel>?>(null);
        }

        return Task.FromResult<IReadOnlyList<CommentReadModel>?>(
            Comments.Where(c => c.TaskId == taskId).OrderBy(c => c.CreatedAt).Skip(skip).Take(take).ToList());
    }

    public Task<CommentReadModel?> GetCommentAsync(
        Guid taskId, Guid commentId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(GetCommentAsync));
        return Task.FromResult(IsVisible(taskId, userId, isAdmin)
            ? Comments.FirstOrDefault(c => c.TaskId == taskId && c.Id == commentId)
            : null);
    }

    public Task<IReadOnlyList<ActivityEntryReadModel>?> ListActivityAsync(
        Guid taskId, Guid userId, bool isAdmin, int skip, int take, CancellationToken cancellationToken)
    {
        Calls.Add(nameof(ListActivityAsync));
        return Task.FromResult<IReadOnlyList<ActivityEntryReadModel>?>(IsVisible(taskId, userId, isAdmin) ? [] : null);
    }
}

/// <summary>
/// <see cref="IOptimisticUnitOfWork"/> fake that models the atomic version check in memory.
/// Versions: an aggregate has <see cref="DefaultVersion"/> unless <see cref="SetVersion"/> says otherwise; every successful
/// versioned save bumps the version of the saved aggregate. Knobs: <see cref="FailNextSaves"/> makes the next N
/// Result-returning saves fail with <see cref="ConcurrencyErrors.PreconditionFailed"/> (a concurrent writer);
/// <see cref="BeforeSave"/> runs before each Result-returning save so a test can change versions to simulate a race.
/// Counters: <see cref="SuccessfulSaves"/>, <see cref="SaveAttempts"/>, <see cref="Discards"/>, <see cref="LastExpectedVersion"/>.
/// </summary>
internal sealed class FakeOptimisticUnitOfWork : IOptimisticUnitOfWork
{
    public const long DefaultVersion = 1;

    private readonly Dictionary<object, long> _versions = new(ReferenceEqualityComparer.Instance);

    public int FailNextSaves { get; set; }

    public int SuccessfulSaves { get; private set; }

    public int SaveAttempts { get; private set; }

    public int Discards { get; private set; }

    public long? LastExpectedVersion { get; private set; }

    public Action? BeforeSave { get; set; }

    public Action? OnDiscard { get; set; }

    public void SetVersion(object aggregate, long version) => _versions[aggregate] = version;

    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull =>
        _versions.GetValueOrDefault(aggregate, DefaultVersion);

    public Task<Result> SaveChangesAsync<TId>(
        AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull
    {
        SaveAttempts++;
        LastExpectedVersion = expectedVersion;
        BeforeSave?.Invoke();

        if (FailNextSaves > 0)
        {
            FailNextSaves--;
            return Task.FromResult(Result.Failure(ConcurrencyErrors.PreconditionFailed));
        }

        var stored = GetLoadedVersion(aggregate);
        if (stored != expectedVersion)
        {
            return Task.FromResult(Result.Failure(ConcurrencyErrors.PreconditionFailed));
        }

        _versions[aggregate] = stored + 1;
        SuccessfulSaves++;
        return Task.FromResult(Result.Success());
    }

    public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
    {
        SaveAttempts++;
        LastExpectedVersion = null;
        BeforeSave?.Invoke();

        if (FailNextSaves > 0)
        {
            FailNextSaves--;
            return Task.FromResult(Result.Failure(ConcurrencyErrors.PreconditionFailed));
        }

        SuccessfulSaves++;
        return Task.FromResult(Result.Success());
    }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        SaveAttempts++;
        SuccessfulSaves++;
        return Task.FromResult(1);
    }

    public void DiscardChanges()
    {
        Discards++;
        OnDiscard?.Invoke();
    }
}
