namespace TaskPilot.Domain.Identity.Teams.Queries;

public sealed record TeamReadModel(Guid Id, string Name, IReadOnlyList<TeamMemberReadModel> Members)
{
    public static TeamReadModel From(Team team)
    {
        ArgumentNullException.ThrowIfNull(team);
        return new TeamReadModel(
            team.Id.Value,
            team.Name.Value,
            team.Members.OrderBy(m => m.JoinedAt).ThenBy(m => m.Id.Value).Select(m => new TeamMemberReadModel(m.Id.Value, m.JoinedAt)).ToList());
    }
}
