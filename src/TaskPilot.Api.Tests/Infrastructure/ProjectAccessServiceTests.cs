using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Teams;
using TaskPilot.Domain.Identity.Users;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Tests.Identity;
using TaskPilot.Domain.Tests.Identity.Auth;
using TaskPilot.Infrastructure.Identity;

namespace TaskPilot.Api.Tests.Infrastructure;

public class ProjectAccessServiceTests
{
    private readonly InMemoryProjectRepository _projects = new();
    private readonly InMemoryTeamRepository _teams = new();
    private readonly InMemoryUserRepository _users = new();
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

    private ProjectAccessService For(UserId user, Role role) => new(new FakeCurrentUser(user, role), _projects, _teams, _users);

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

    private User AddUser(Role role, bool active = true)
    {
        var admin = IdentityTestData.InitialAdmin();
        var user = IdentityTestData.UserCreatedBy(admin, role, $"{Guid.NewGuid():N}@example.com");
        if (!active)
        {
            user.Deactivate(IdentityTestData.Now, activeAdminCount: 2);
        }

        _users.Items.Add(user);
        return user;
    }

    [Fact]
    public async Task CanUserAccessAppliesTheSameRuleToAnotherUser()
    {
        var granted = AddUser(Role.Member);
        _teams.Items[0].AddMember(granted.Id, IdentityTestData.Now);
        var outsider = AddUser(Role.Member);
        var admin = AddUser(Role.Admin);
        var service = For(UserId.New(), Role.Member);

        Assert.True(await service.CanUserAccessAsync(_project.Id, granted.Id));
        Assert.False(await service.CanUserAccessAsync(_project.Id, outsider.Id));
        Assert.True(await service.CanUserAccessAsync(_project.Id, admin.Id));
        Assert.False(await service.CanUserAccessAsync(ProjectId.New(), admin.Id));
    }

    [Fact]
    public async Task CanUserAccessDeniesUnknownAndInactiveUsers()
    {
        var inactive = AddUser(Role.Admin, active: false);
        var service = For(UserId.New(), Role.Admin);

        Assert.False(await service.CanUserAccessAsync(_project.Id, UserId.New()));
        Assert.False(await service.CanUserAccessAsync(_project.Id, inactive.Id));
    }
}
