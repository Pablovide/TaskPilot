using Microsoft.EntityFrameworkCore;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Teams.Queries;
using TaskPilot.Infrastructure.Persistence;

namespace TaskPilot.Infrastructure.Queries;

internal sealed class TeamReadStore(TaskPilotDbContext db) : ITeamReadStore
{
    public async Task<IReadOnlyList<TeamReadModel>> ListForUserAsync(Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var teams = await Visible(userId, isAdmin).OrderBy(t => t.Name.Value).ToListAsync(cancellationToken);
        return teams.Select(TeamReadModel.From).ToList();
    }

    public async Task<TeamReadModel?> GetAsync(Guid teamId, Guid userId, bool isAdmin, CancellationToken cancellationToken)
    {
        var id = new TeamId(teamId);
        var team = await Visible(userId, isAdmin).FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
        return team is null ? null : TeamReadModel.From(team);
    }

    // The team visibility rule (U3): administrators see every team, a member only the teams they belong to.
    // DECISION: compare strongly typed ids (see ProjectVisibility.VisibleTo).
    private IQueryable<Team> Visible(Guid userId, bool isAdmin)
    {
        var member = new UserId(userId);
        return db.Set<Team>().AsNoTracking().Include(t => t.Members)
            .Where(t => isAdmin || t.Members.Any(m => m.Id == member));
    }
}
