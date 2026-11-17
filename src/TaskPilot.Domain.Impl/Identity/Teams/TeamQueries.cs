using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams.Queries;

namespace TaskPilot.Domain.Identity.Teams;

/// <summary>ListTeams / GetTeam (U3): an administrator sees every team, a member only the teams they belong to.</summary>
public sealed class TeamQueries(ITeamReadStore store)
{
    public Task<IReadOnlyList<TeamReadModel>> ListAsync(Guid userId, bool isAdmin, CancellationToken cancellationToken = default) =>
        store.ListForUserAsync(userId, isAdmin, cancellationToken);

    // A missing team and an invisible one are the same 404 (ADR 0033).
    public async Task<Result<TeamReadModel>> GetAsync(Guid teamId, Guid userId, bool isAdmin, CancellationToken cancellationToken = default)
    {
        var team = await store.GetAsync(teamId, userId, isAdmin, cancellationToken);
        return team is null ? Result.Failure<TeamReadModel>(AuthErrors.TeamNotFound) : Result.Success(team);
    }
}
