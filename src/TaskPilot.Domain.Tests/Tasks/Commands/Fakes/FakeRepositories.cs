using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Tasks.Commands.Fakes;

/// <summary>
/// In-memory <see cref="ITaskItemRepository"/> for the task command tests. Knobs: <see cref="Items"/> is the store (add
/// tasks directly); <see cref="Added"/> lists what <c>AddAsync</c> received; <see cref="Updated"/> what <c>UpdateAsync</c>
/// received. Reads return the same instances (like a tracked EF load). Like the EF repository (3.6 review 1 R1-06),
/// <c>UpdateAsync</c> refuses an instance the fake did not hand out through a tracked read (<c>GetByIdAsync</c>,
/// <c>GetByNumberAsync</c>) or <c>AddAsync</c>: the untracked <c>GetByProjectAsync</c> does not count.
/// </summary>
internal sealed class FakeTaskItemRepository : ITaskItemRepository
{
    private readonly HashSet<TaskItem> _tracked = new(ReferenceEqualityComparer.Instance);

    public List<TaskItem> Items { get; } = [];

    public List<TaskItem> Added { get; } = [];

    public List<TaskItem> Updated { get; } = [];

    public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Track(Items.FirstOrDefault(t => t.Id == id)));

    public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default)
    {
        Items.Add(taskItem);
        Added.Add(taskItem);
        Track(taskItem);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default)
    {
        TrackedGuard.ThrowIfNotHandedOut(_tracked, taskItem);
        Updated.Add(taskItem);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(
        ProjectId projectId, TaskStatus? status = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TaskItem>>(
            Items.Where(t => t.ProjectId == projectId && (status is null || t.Status == status)).ToList());

    public Task<decimal?> GetMaxPositionAsync(
        ProjectId projectId, TaskStatus status, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Where(t => t.ProjectId == projectId && t.Status == status)
            .Select(t => (decimal?)t.Position).Max());

    public Task<TaskItem?> GetByNumberAsync(
        ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) =>
        Task.FromResult(Track(Items.FirstOrDefault(t => t.ProjectId == projectId && t.Number == number)));

    private TaskItem? Track(TaskItem? task)
    {
        if (task is not null)
        {
            _tracked.Add(task);
        }

        return task;
    }
}

/// <summary>The fakes' version of the EF repositories' detached-aggregate guard (3.6 review 1 R1-06).</summary>
internal static class TrackedGuard
{
    public static void ThrowIfNotHandedOut<T>(HashSet<T> tracked, T aggregate)
        where T : class
    {
        if (!tracked.Contains(aggregate))
        {
            throw new InvalidOperationException("Detached aggregate: load it tracked before updating it.");
        }
    }
}

/// <summary>In-memory <see cref="IProjectRepository"/>. Knobs: <see cref="Items"/> (add projects directly), <see cref="Added"/>, <see cref="Updated"/>.</summary>
internal sealed class FakeProjectRepository : IProjectRepository
{
    public List<Project> Items { get; } = [];

    public List<Project> Added { get; } = [];

    public List<Project> Updated { get; } = [];

    public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

    public Task AddAsync(Project project, CancellationToken cancellationToken = default)
    {
        Items.Add(project);
        Added.Add(project);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(p => p.Key == key));

    public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(
        IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Project>>(Items.Where(p => p.HasAccess(teamIds)).ToList());

    public Task UpdateAsync(Project project, CancellationToken cancellationToken = default)
    {
        Updated.Add(project);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Project>>([]);
}

/// <summary>In-memory <see cref="IUserRepository"/>. Knobs: <see cref="Items"/> (add users directly).</summary>
internal sealed class FakeUserRepository : IUserRepository
{
    public List<User> Items { get; } = [];

    public Task<User?> GetByIdAsync(UserId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(u => u.Id == id));

    public Task AddAsync(User user, CancellationToken cancellationToken = default)
    {
        Items.Add(user);
        return Task.CompletedTask;
    }

    public Task<User?> GetByEmailAsync(Email email, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(u => u.Email == email));

    public Task<bool> ExistsByEmailAsync(Email email, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(u => u.Email == email));

    public Task<int> CountActiveAdminsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Count(u => u.IsActive && u.Role == Role.Admin));

    public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(u => u.RefreshTokens.Any(t => t.TokenHash == tokenHash)));

    public Task UpdateAsync(User user, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<User>> GetByTeamAsync(TeamId teamId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<User>>([]);
}

/// <summary>
/// In-memory <see cref="IRefinementRoundRepository"/>. Knobs: <see cref="Items"/> (add rounds directly). <c>UpdateAsync</c>
/// refuses a round not handed out by a tracked read (<c>GetByIdAsync</c>, <c>GetLatestOpenByTaskAsync</c>) or
/// <c>AddAsync</c>; <c>GetByTaskAsync</c> is untracked, as in EF (R1-06).
/// </summary>
internal sealed class FakeRefinementRoundRepository : IRefinementRoundRepository
{
    private readonly HashSet<RefinementRound> _tracked = new(ReferenceEqualityComparer.Instance);

    public List<RefinementRound> Items { get; } = [];

    public Task<RefinementRound?> GetByIdAsync(RefinementRoundId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Track(Items.FirstOrDefault(r => r.Id == id)));

    public Task AddAsync(RefinementRound round, CancellationToken cancellationToken = default)
    {
        Items.Add(round);
        Track(round);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(RefinementRound round, CancellationToken cancellationToken = default)
    {
        TrackedGuard.ThrowIfNotHandedOut(_tracked, round);
        return Task.CompletedTask;
    }

    public Task RemoveAsync(RefinementRound round, CancellationToken cancellationToken = default)
    {
        Items.Remove(round);
        return Task.CompletedTask;
    }

    public Task<int> CountByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Count(r => r.TaskItemId == taskItemId));

    public Task<IReadOnlyList<RefinementRound>> GetByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<RefinementRound>>(Items.Where(r => r.TaskItemId == taskItemId).ToList());

    public Task<RefinementRound?> GetLatestOpenByTaskAsync(TaskItemId taskItemId, CancellationToken cancellationToken = default) =>
        Task.FromResult(Track(Items.LastOrDefault(r => r.TaskItemId == taskItemId && r.Outcome == RefinementOutcome.Open)));

    private RefinementRound? Track(RefinementRound? round)
    {
        if (round is not null)
        {
            _tracked.Add(round);
        }

        return round;
    }
}
