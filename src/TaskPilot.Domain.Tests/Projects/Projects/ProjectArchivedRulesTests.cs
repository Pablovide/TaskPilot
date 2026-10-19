using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectArchivedRulesTests
{
    [Fact]
    public void GrantAndRevokeStillWorkOnAnArchivedProject()
    {
        var project = NewProject();
        project.Archive();
        var team = TeamId.New();

        var granted = project.GrantAccess(team, UserId.New(), Role.Admin, Now);
        var revoked = project.RevokeAccess(team, Role.Admin, Now);

        Assert.True(granted.IsSuccess);
        Assert.True(revoked.IsSuccess);
    }

    [Fact]
    public void RepositoryCanStillBeConfiguredOnAnArchivedProject()
    {
        var project = NewProject();
        project.Archive();

        var result = project.LinkRepository(Url(), Branch(), null, Role.Admin, []);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void ReservedNumbersAreNeverReusedAcrossArchiveCycles()
    {
        var project = NewProject();
        var first = project.ReserveTaskNumber().Value;
        project.Archive();
        project.Unarchive();

        var second = project.ReserveTaskNumber().Value;

        Assert.NotEqual(first, second);
        Assert.Equal(3, project.NextTaskNumber);
    }

    [Fact]
    public void CreationDoesNotRequireAnAdminRole()
    {
        var parameters = typeof(TaskPilot.Domain.Projects.Projects.Project)
            .GetMethod(nameof(TaskPilot.Domain.Projects.Projects.Project.Create))!
            .GetParameters();

        Assert.DoesNotContain(parameters, p => p.ParameterType == typeof(Role));
    }
}
