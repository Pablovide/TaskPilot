using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectAccessTests
{
    [Fact]
    public void GrantAccessAsAdminAddsAccessAndRaisesEvent()
    {
        var project = NewProject();
        var team = TeamId.New();
        var admin = UserId.New();

        var result = project.GrantAccess(team, admin, Role.Admin, Now);

        Assert.True(result.IsSuccess);
        var access = Assert.Single(project.Accesses);
        Assert.Equal(team, access.Id);
        Assert.Equal(admin, access.GrantedBy);
        Assert.Equal(Now, access.GrantedAt);
        var raised = Assert.IsType<ProjectAccessGranted>(Assert.Single(project.DomainEvents));
        Assert.Equal(new ProjectAccessGranted(project.Id, team, admin, Now), raised);
    }

    [Fact]
    public void GrantAccessAsMemberFails()
    {
        var project = NewProject();

        var result = project.GrantAccess(TeamId.New(), UserId.New(), Role.Member, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NotAdmin, result.Error);
        Assert.Empty(project.Accesses);
        Assert.Empty(project.DomainEvents);
    }

    [Fact]
    public void GrantAccessTwiceToSameTeamFails()
    {
        var team = TeamId.New();
        var project = WithAccess(team);

        var result = project.GrantAccess(team, UserId.New(), Role.Admin, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.AccessAlreadyGranted, result.Error);
        Assert.Single(project.Accesses);
        Assert.Empty(project.DomainEvents);
    }

    [Fact]
    public void GrantAccessToSeveralTeamsSucceeds()
    {
        var project = WithAccess(TeamId.New());

        var result = project.GrantAccess(TeamId.New(), UserId.New(), Role.Admin, Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(2, project.Accesses.Count);
    }

    [Fact]
    public void RevokeAccessAsAdminRemovesAccessAndRaisesEvent()
    {
        var team = TeamId.New();
        var project = WithAccess(team);
        var later = Now.AddDays(1);

        var result = project.RevokeAccess(team, Role.Admin, later);

        Assert.True(result.IsSuccess);
        Assert.Empty(project.Accesses);
        var raised = Assert.IsType<ProjectAccessRevoked>(Assert.Single(project.DomainEvents));
        Assert.Equal(new ProjectAccessRevoked(project.Id, team, later), raised);
    }

    [Fact]
    public void RevokeAccessAsMemberFailsAndKeepsAccess()
    {
        var team = TeamId.New();
        var project = WithAccess(team);

        var result = project.RevokeAccess(team, Role.Member, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NotAdmin, result.Error);
        Assert.Single(project.Accesses);
        Assert.Empty(project.DomainEvents);
    }

    [Fact]
    public void RevokeAccessOfUnknownTeamFails()
    {
        var project = WithAccess(TeamId.New());

        var result = project.RevokeAccess(TeamId.New(), Role.Admin, Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.AccessNotFound, result.Error);
        Assert.Single(project.Accesses);
    }

    [Fact]
    public void HasAccessIsTrueWhenAnyTeamHasGrant()
    {
        var granted = TeamId.New();
        var project = WithAccess(granted);

        Assert.True(project.HasAccess(Teams(TeamId.New(), granted)));
    }

    [Fact]
    public void HasAccessIsFalseWhenNoTeamHasGrant()
    {
        var project = WithAccess(TeamId.New());

        Assert.False(project.HasAccess(Teams(TeamId.New())));
    }

    [Fact]
    public void HasAccessIsFalseForNoTeams()
    {
        Assert.False(WithAccess(TeamId.New()).HasAccess([]));
    }

    [Fact]
    public void HasAccessRejectsNullTeams()
    {
        Assert.Throws<ArgumentNullException>(() => NewProject().HasAccess(null!));
    }

    [Fact]
    public void AccessesCannotBeMutatedThroughTheExposedList()
    {
        var project = WithAccess(TeamId.New());

        Assert.False(project.Accesses is List<ProjectAccess>);
    }
}
