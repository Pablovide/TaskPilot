using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Identity;

internal sealed class UserRepository(TaskPilotDbContext dbContext) : IUserRepository
{
    // DECISION (task 3.4): same as ProjectRepository: a user added in this unit of work is found before SaveChanges.
    public Task<User?> GetByIdAsync(UserId id, CancellationToken cancellationToken = default) =>
        dbContext.Set<User>().Local.FirstOrDefault(u => u.Id == id) is { } added
            && dbContext.Entry(added).State == EntityState.Added
            ? Task.FromResult<User?>(added)
            : dbContext.Set<User>()
                .Include(u => u.RefreshTokens)
                .FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public async Task AddAsync(User user, CancellationToken cancellationToken = default) =>
        await dbContext.Set<User>().AddAsync(user, cancellationToken);

    // DECISION: the aggregate is loaded through tracked reads, so change detection persists it; Update only attaches
    // an aggregate that is not yet tracked.
    public Task UpdateAsync(User user, CancellationToken cancellationToken = default)
    {
        if (dbContext.Entry(user).State == EntityState.Detached)
        {
            dbContext.Set<User>().Update(user);
        }

        return Task.CompletedTask;
    }

    public Task<User?> GetByEmailAsync(Email email, CancellationToken cancellationToken = default) =>
        dbContext.Set<User>()
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.Email.Value == email.Value, cancellationToken);

    public Task<bool> ExistsByEmailAsync(Email email, CancellationToken cancellationToken = default) =>
        dbContext.Set<User>().AnyAsync(u => u.Email.Value == email.Value, cancellationToken);

    public Task<int> CountActiveAdminsAsync(CancellationToken cancellationToken = default) =>
        dbContext.Set<User>().CountAsync(u => u.IsActive && u.Role == Role.Admin, cancellationToken);

    public Task<User?> GetByRefreshTokenHashAsync(string tokenHash, CancellationToken cancellationToken = default) =>
        dbContext.Set<User>()
            .Include(u => u.RefreshTokens)
            .FirstOrDefaultAsync(u => u.RefreshTokens.Any(t => t.TokenHash == tokenHash), cancellationToken);

    public async Task<IReadOnlyList<User>> GetByTeamAsync(TeamId teamId, CancellationToken cancellationToken = default) =>
        await dbContext.Set<User>()
            .AsNoTracking()
            .Where(u => dbContext.Set<Team>().Any(t => t.Id == teamId && t.Members.Any(m => m.Id == u.Id)))
            .OrderBy(u => u.DisplayName.Value)
            .ToListAsync(cancellationToken);
}
