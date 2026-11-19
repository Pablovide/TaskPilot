using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Teams.Queries;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Identity.Teams;

/// <summary>
/// Team writes (U6). Administrator-only by policy at the Api; nothing here depends on the caller. <c>now</c> is a parameter (B12).
/// DECISION: a failed save (concurrent writer or a unique-index race on the name) answers <see cref="ConcurrencyErrors.Conflict"/>
/// (409): teams declare no ETag (ADR 0039), so there is no If-Match to fail.
/// </summary>
public sealed class TeamCommands(ITeamRepository teams, IUserRepository users, IOptimisticUnitOfWork unitOfWork)
{
    public async Task<Result<TeamReadModel>> CreateAsync(string? name, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var teamName = TeamName.Create(name);
        if (teamName.IsFailure)
        {
            return Result.Failure<TeamReadModel>(teamName.Error);
        }

        var team = Team.Create(teamName.Value, await teams.ExistsByNameAsync(teamName.Value, cancellationToken), now);
        if (team.IsFailure)
        {
            return Result.Failure<TeamReadModel>(team.Error);
        }

        await teams.AddAsync(team.Value, cancellationToken);
        return await SaveAsync(team.Value, cancellationToken);
    }

    // DECISION (U6): inactive users can be added; they cannot log in anyway. Rejected: IdentityErrors.UserInactive (403).
    public async Task<Result<TeamReadModel>> AddMemberAsync(
        TeamId teamId, UserId userId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        var team = await teams.GetByIdAsync(teamId, cancellationToken);
        if (team is null)
        {
            return Result.Failure<TeamReadModel>(AuthErrors.TeamNotFound);
        }

        if (await users.GetByIdAsync(userId, cancellationToken) is null)
        {
            return Result.Failure<TeamReadModel>(IdentityErrors.UserNotFound);
        }

        var added = team.AddMember(userId, now);
        if (added.IsFailure)
        {
            return Result.Failure<TeamReadModel>(added.Error);
        }

        await teams.UpdateAsync(team, cancellationToken);
        return await SaveAsync(team, cancellationToken);
    }

    public async Task<Result> RemoveMemberAsync(TeamId teamId, UserId userId, CancellationToken cancellationToken = default)
    {
        var team = await teams.GetByIdAsync(teamId, cancellationToken);
        if (team is null)
        {
            return Result.Failure(AuthErrors.TeamNotFound);
        }

        var removed = team.RemoveMember(userId);
        if (removed.IsFailure)
        {
            return removed;
        }

        await teams.UpdateAsync(team, cancellationToken);
        var saved = await SaveAsync(team, cancellationToken);
        return saved.IsFailure ? Result.Failure(saved.Error) : Result.Success();
    }

    private async Task<Result<TeamReadModel>> SaveAsync(Team team, CancellationToken cancellationToken)
    {
        var saved = await unitOfWork.SaveCheckedAsync(cancellationToken);
        if (saved.IsFailure)
        {
            unitOfWork.DiscardChanges();
            return Result.Failure<TeamReadModel>(ConcurrencyErrors.Conflict);
        }

        return Result.Success(TeamReadModel.From(team));
    }
}
