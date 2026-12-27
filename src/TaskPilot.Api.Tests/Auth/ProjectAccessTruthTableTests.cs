using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tests.Identity;
using TaskPilot.Domain.Tests.Identity.Auth;
using TaskPilot.Infrastructure.Identity;

namespace TaskPilot.Api.Tests.Auth;

/// <summary>
/// B4: the guard with the real access service (Infrastructure) over in-memory repositories, pinned to the one truth table that
/// <c>ProjectVisibility.VisibleTo</c> (the SQL twin used by the list stores) and <c>Project.HasAccess</c> also express.
/// </summary>
// DECISION: ProjectVisibility is an IQueryable over TaskPilotDbContext and needs a database provider; no in-memory provider is
// allowed (no new package) and live database tests belong to task 3.8. The twin is pinned here by the same table through
// Project.HasAccess (which its comment says it mirrors) and checked end to end by the api-kanban e2e (member sees / does not see).
public class ProjectAccessTruthTableTests
{
    private readonly InMemoryProjectRepository _projects = new();
    private readonly InMemoryTeamRepository _teams = new();
    private readonly InMemoryUserRepository _users = new();
    private readonly InMemoryTaskRepository _tasks = new();
    private readonly Project _project;
    private readonly UserId _granted = UserId.New();
    private readonly UserId _ungranted = UserId.New();

    public ProjectAccessTruthTableTests()
    {
        var now = IdentityTestData.Now;
        var grantedTeam = Team.Create(TeamName.Create("Core").Value, nameTaken: false, now).Value;
        grantedTeam.AddMember(_granted, now);
        var otherTeam = Team.Create(TeamName.Create("Other").Value, nameTaken: false, now).Value;
        otherTeam.AddMember(_ungranted, now);
        _teams.Items.AddRange([grantedTeam, otherTeam]);
        _project = Project.Create(ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, now).Value;
        _project.GrantAccess(grantedTeam.Id, UserId.New(), Role.Admin, now);
        _projects.Items.Add(_project);
    }

    private ProjectAccessGuard GuardFor(UserId user, Role role) =>
        new(_projects, _tasks, new ProjectAccessService(new FakeCurrentUser(user, role), _projects, _teams, _users));

    public static TheoryData<string, bool> Table => new()
    {
        { "admin", true },
        { "member of a granted team", true },
        { "member of a team without a grant", false },
        { "member of no team", false },
    };

    [Theory]
    [MemberData(nameof(Table))]
    public async Task GuardAndHasAccessAgreeOnTheTruthTable(string who, bool expected)
    {
        var (user, role) = who switch
        {
            "admin" => (UserId.New(), Role.Admin),
            "member of a granted team" => (_granted, Role.Member),
            "member of a team without a grant" => (_ungranted, Role.Member),
            _ => (UserId.New(), Role.Member),
        };

        var guarded = await GuardFor(user, role).GetProjectAsync(_project.Id);
        var teamIds = await _teams.GetTeamIdsForUserAsync(user);
        var visible = role == Role.Admin || _project.HasAccess(teamIds);

        Assert.Equal(expected, guarded.IsSuccess);
        Assert.Equal(expected, visible);
        if (!expected)
        {
            Assert.Equal(ProjectErrors.NotFound, guarded.Error);
        }
    }

    [Theory]
    [InlineData(Role.Admin)]
    [InlineData(Role.Member)]
    public async Task AMissingProjectIsNotFoundForEveryone(Role role)
    {
        var result = await GuardFor(_granted, role).GetProjectAsync(ProjectId.New());

        Assert.Equal(ProjectErrors.NotFound, result.Error);
    }

    [Fact]
    public async Task ARevokedGrantTakesEffectOnTheNextCall()
    {
        var guard = GuardFor(_granted, Role.Member);
        Assert.True((await guard.GetProjectAsync(_project.Id)).IsSuccess);

        _project.RevokeAccess(_teams.Items[0].Id, Role.Admin, IdentityTestData.Now);

        Assert.Equal(ProjectErrors.NotFound, (await guard.GetProjectAsync(_project.Id)).Error);
    }
}
