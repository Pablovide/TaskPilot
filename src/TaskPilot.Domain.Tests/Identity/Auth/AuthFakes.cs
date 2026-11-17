using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tasks.TaskItems;
using TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus;

namespace TaskPilot.Domain.Tests.Identity.Auth;

internal sealed class FakeClock(DateTimeOffset now) : TimeProvider
{
    public DateTimeOffset Now { get; set; } = now;

    public override DateTimeOffset GetUtcNow() => Now;
}

internal sealed class FakeUnitOfWork : IOptimisticUnitOfWork
{
    public int Saves { get; private set; }

    /// <summary>The next N checked saves fail as a concurrent writer / unique-index race would.</summary>
    public int FailNextCheckedSaves { get; set; }

    public int Discards { get; private set; }

    public Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        Saves++;
        return Task.FromResult(1);
    }

    public long GetLoadedVersion<TId>(AggregateRoot<TId> aggregate)
        where TId : notnull => 1;

    public Task<Result> SaveChangesAsync<TId>(
        AggregateRoot<TId> aggregate, long expectedVersion, CancellationToken cancellationToken = default)
        where TId : notnull => SaveCheckedAsync(cancellationToken);

    public Task<Result> SaveCheckedAsync(CancellationToken cancellationToken = default)
    {
        if (FailNextCheckedSaves > 0)
        {
            FailNextCheckedSaves--;
            return Task.FromResult(Result.Failure(ConcurrencyErrors.PreconditionFailed));
        }

        Saves++;
        return Task.FromResult(Result.Success());
    }

    public void DiscardChanges() => Discards++;
}

internal sealed class FakePasswordHasher : IPasswordHasher
{
    public int Verifications { get; private set; }

    public string Hash(string password) => "hash:" + password;

    public bool Verify(string passwordHash, string password)
    {
        Verifications++;
        return passwordHash == "hash:" + password;
    }
}

internal sealed class SequentialTokenGenerator : IRefreshTokenGenerator
{
    private int _next;

    public string Generate() => $"token-{++_next}";

    public string Hash(string token) => $"sha({token})";
}

internal sealed class FakeAccessTokenIssuer : IAccessTokenIssuer
{
    public AccessToken Issue(User user, DateTimeOffset now) => new($"jwt-for-{user.Id}", 900);
}

internal sealed class InMemoryUserRepository : IUserRepository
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

internal sealed class InMemoryTeamRepository : ITeamRepository
{
    public List<Team> Items { get; } = [];

    public Task<Team?> GetByIdAsync(TeamId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(t => t.Id == id));

    public Task AddAsync(Team team, CancellationToken cancellationToken = default)
    {
        Items.Add(team);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsByNameAsync(TeamName name, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(t => t.Name == name));

    public Task<IReadOnlyList<TeamId>> GetTeamIdsForUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TeamId>>(Items.Where(t => t.HasMember(userId)).Select(t => t.Id).ToList());

    public Task UpdateAsync(Team team, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task RemoveAsync(Team team, CancellationToken cancellationToken = default)
    {
        Items.Remove(team);
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<Team>> GetByUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Team>>(Items.Where(t => t.HasMember(userId)).ToList());
}

internal sealed class InMemoryProjectRepository : IProjectRepository
{
    public List<Project> Items { get; } = [];

    public Task<Project?> GetByIdAsync(ProjectId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(p => p.Id == id));

    public Task AddAsync(Project project, CancellationToken cancellationToken = default)
    {
        Items.Add(project);
        return Task.CompletedTask;
    }

    public Task<bool> ExistsByKeyAsync(ProjectKey key, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Any(p => p.Key == key));

    public Task<IReadOnlyList<Project>> GetAccessibleToTeamsAsync(
        IReadOnlyCollection<TeamId> teamIds, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Project>>(Items.Where(p => p.HasAccess(teamIds)).ToList());

    public Task UpdateAsync(Project project, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<Project>> GetAccessibleToUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<Project>>([]);
}

internal sealed class InMemoryTaskRepository : ITaskItemRepository
{
    public List<TaskItem> Items { get; } = [];

    public Task<TaskItem?> GetByIdAsync(TaskItemId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(t => t.Id == id));

    public Task AddAsync(TaskItem taskItem, CancellationToken cancellationToken = default)
    {
        Items.Add(taskItem);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(TaskItem taskItem, CancellationToken cancellationToken = default) => Task.CompletedTask;

    public Task<IReadOnlyList<TaskItem>> GetByProjectAsync(
        ProjectId projectId, TaskStatus? status = null, CancellationToken cancellationToken = default) =>
        Task.FromResult<IReadOnlyList<TaskItem>>(
            Items.Where(t => t.ProjectId == projectId && (status is null || t.Status == status)).ToList());

    public Task<decimal?> GetMaxPositionAsync(ProjectId projectId, TaskStatus status, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.Where(t => t.ProjectId == projectId && t.Status == status).Select(t => (decimal?)t.Position).Max());

    public Task<TaskItem?> GetByNumberAsync(ProjectId projectId, TaskNumber number, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(t => t.ProjectId == projectId && t.Number == number));
}

internal sealed class InMemoryRoundRepository : IRefinementRoundRepository
{
    public List<RefinementRound> Items { get; } = [];

    public Task<RefinementRound?> GetByIdAsync(RefinementRoundId id, CancellationToken cancellationToken = default) =>
        Task.FromResult(Items.FirstOrDefault(r => r.Id == id));

    public Task AddAsync(RefinementRound round, CancellationToken cancellationToken = default)
    {
        Items.Add(round);
        return Task.CompletedTask;
    }

    public Task UpdateAsync(RefinementRound round, CancellationToken cancellationToken = default) => Task.CompletedTask;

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
        Task.FromResult(Items.LastOrDefault(r => r.TaskItemId == taskItemId && r.Outcome == RefinementOutcome.Open));
}

internal sealed class FakeCurrentUser(UserId userId, Role role) : ICurrentUser
{
    public UserId UserId { get; } = userId;

    public Role Role { get; } = role;
}
