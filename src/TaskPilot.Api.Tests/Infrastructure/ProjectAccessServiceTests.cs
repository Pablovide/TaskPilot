using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tests.Identity;
using TaskPilot.Domain.Tests.Identity.Auth;
using TaskPilot.Infrastructure.Identity;

namespace TaskPilot.Api.Tests.Infrastructure;

public class ProjectAccessServiceTests
{
    private readonly InMemoryProjectRepository _projects = new();
    private readonly InMemoryTeamRepository _teams = new();
    private readonly Project _project;
    private readonly UserId _member = UserId.New();

    public ProjectAccessServiceTests()
    {
        var now = IdentityTestData.Now;
        var team = Team.Create(TeamName.Create("Core").Value, nameTaken: false, now).Value;
        team.AddMember(_member, now);
        _teams.Items.Add(team);
        _project = Project.Create(ProjectName.Create("Alpha").Value, ProjectKey.Create("ALP").Value, null, keyTaken: false, now).Value;
        _project.GrantAccess(team.Id, UserId.New(), Role.Admin, now);
        _projects.Items.Add(_project);
    }

    private ProjectAccessService For(UserId user, Role role) => new(new FakeCurrentUser(user, role), _projects, _teams);

    [Fact]
    public async Task MemberOfAGrantedTeamHasAccess()
    {
        Assert.True(await For(_member, Role.Member).CanAccessAsync(_project.Id));
    }

    [Fact]
    public async Task MemberOutsideTheTeamsCannotAccessAndAMissingProjectIsIndistinguishable()
    {
        var service = For(UserId.New(), Role.Member);

        Assert.False(await service.CanAccessAsync(_project.Id));
        Assert.False(await service.CanAccessAsync(ProjectId.New()));
    }

    [Fact]
    public async Task AdminReachesEveryExistingProject()
    {
        var service = For(UserId.New(), Role.Admin);

        Assert.True(await service.CanAccessAsync(_project.Id));
        Assert.False(await service.CanAccessAsync(ProjectId.New()));
    }
}
