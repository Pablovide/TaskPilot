using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Teams;

namespace TaskPilot.Infrastructure.Persistence.Repositories.Identity;

internal sealed class TeamRepository(TaskPilotDbContext dbContext) : ITeamRepository
{
    public Task<Team?> GetByIdAsync(TeamId id, CancellationToken cancellationToken = default) =>
        dbContext.Set<Team>()
            .Include(t => t.Members)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);

    public async Task AddAsync(Team team, CancellationToken cancellationToken = default) =>
        await dbContext.Set<Team>().AddAsync(team, cancellationToken);

    // DECISION: the aggregate is loaded through tracked reads, so change detection persists it; Update only attaches
    // an aggregate that is not yet tracked.
    public Task UpdateAsync(Team team, CancellationToken cancellationToken = default)
    {
        if (dbContext.Entry(team).State == EntityState.Detached)
        {
            dbContext.Set<Team>().Update(team);
        }

        return Task.CompletedTask;
    }

    // DECISION: the domain defines no team deletion, but the persistence brief asks for CRUD on roots, so RemoveAsync
    // is implemented. Members cascade; a team still referenced by ProjectAccess fails on the NO ACTION FK at save time.
    public Task RemoveAsync(Team team, CancellationToken cancellationToken = default)
    {
        dbContext.Set<Team>().Remove(team);
        return Task.CompletedTask;
    }

    // DECISION (ADR 0155): Teams.Name has the nondeterministic ICU "case_insensitive" collation, so name uniqueness
    // is case-insensitive here and in the unique index.
    public Task<bool> ExistsByNameAsync(TeamName name, CancellationToken cancellationToken = default) =>
        dbContext.Set<Team>().AnyAsync(t => t.Name.Value == name.Value, cancellationToken);

    public async Task<IReadOnlyList<TeamId>> GetTeamIdsForUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        await dbContext.Set<Team>()
            .AsNoTracking()
            .Where(t => t.Members.Any(m => m.Id == userId))
            .Select(t => t.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<Team>> GetByUserAsync(UserId userId, CancellationToken cancellationToken = default) =>
        await dbContext.Set<Team>()
            .AsNoTracking()
            .Include(t => t.Members)
            .Where(t => t.Members.Any(m => m.Id == userId))
            .OrderBy(t => t.Name.Value)
            .ToListAsync(cancellationToken);
}
