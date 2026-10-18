using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Projects.Projects;

internal static class ProjectBuilder
{
    public static readonly DateTimeOffset Now = new(2026, 1, 15, 10, 0, 0, TimeSpan.Zero);

    public static Project NewProject(string key = "TP")
    {
        var project = Project.Create(
            ProjectName.Create("TaskPilot").Value, ProjectKey.Create(key).Value, "desc", false, Now).Value;
        project.ClearDomainEvents();
        return project;
    }

    public static RepositoryUrl Url(string url = "https://github.com/org/repo.git") => RepositoryUrl.Create(url).Value;

    public static BranchName Branch(string name = "main") => BranchName.Create(name).Value;

    public static EncryptedSecret Secret(string value = "cipher") => EncryptedSecret.Create(value).Value;

    public static TeamId[] Teams(params TeamId[] teams) => teams;

    public static Project WithAccess(TeamId team)
    {
        var project = NewProject();
        project.GrantAccess(team, UserId.New(), Role.Admin, Now);
        project.ClearDomainEvents();
        return project;
    }

    public static Project WithLink(TeamId? team = null)
    {
        var project = NewProject();
        if (team is { } granted)
        {
            project.GrantAccess(granted, UserId.New(), Role.Admin, Now);
        }

        project.LinkRepository(Url(), Branch(), Secret(), Role.Admin, []);
        project.ClearDomainEvents();
        return project;
    }
}
