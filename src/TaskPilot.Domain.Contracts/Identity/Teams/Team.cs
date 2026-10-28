using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Identity.Teams;

public sealed class Team : AggregateRoot<TeamId>
{
    private readonly List<TeamMember> _members = [];

    private Team()
    {
        Name = default!;
    }

    private Team(TeamId id, TeamName name)
        : base(id)
    {
        Name = name;
    }

    public TeamName Name { get; private set; }

    public IReadOnlyList<TeamMember> Members => _members.AsReadOnly();

    // nameTaken comes from ITeamRepository.ExistsByNameAsync.
    // DECISION: name comparison (case-insensitive or not) is decided by the repository implementation.
    // DECISION: teams cannot be renamed or deleted; the spec defines neither.
    public static Result<Team> Create(TeamName name, bool nameTaken, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(name);

        if (nameTaken)
        {
            return Result.Failure<Team>(IdentityErrors.TeamNameTaken);
        }

        var team = new Team(TeamId.New(), name);
        team.Raise(new TeamCreated(team.Id, now));
        return Result.Success(team);
    }

    // DECISION: whether the user exists and is active is verified by the application, not the team.
    public Result AddMember(UserId userId, DateTimeOffset now)
    {
        if (userId.Value == Guid.Empty)
        {
            throw new ArgumentException("A team member requires a non-empty user id.", nameof(userId));
        }

        if (_members.Exists(m => m.Id == userId))
        {
            return Result.Failure(IdentityErrors.MemberAlreadyInTeam);
        }

        _members.Add(TeamMember.Join(userId, now));
        return Result.Success();
    }

    public Result RemoveMember(UserId userId)
    {
        var member = _members.Find(m => m.Id == userId);
        if (member is null)
        {
            return Result.Failure(IdentityErrors.MemberNotInTeam);
        }

        _members.Remove(member);
        return Result.Success();
    }

    public bool HasMember(UserId userId) => _members.Exists(m => m.Id == userId);
}
