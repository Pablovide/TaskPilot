using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class ProjectRepositoryLinkTests
{
    [Fact]
    public void LinkAsAdminSetsLink()
    {
        var project = NewProject();

        var result = project.LinkRepository(Url(), Branch("develop"), Secret(), Role.Admin, []);

        Assert.True(result.IsSuccess);
        var link = project.RepositoryLink;
        Assert.NotNull(link);
        Assert.Equal(Url(), link.Url);
        Assert.Equal(Branch("develop"), link.DefaultBranch);
        Assert.Equal(Secret(), link.Credential);
        Assert.Null(link.LastSyncedAt);
    }

    [Fact]
    public void LinkAsMemberWithAccessSucceedsWithoutCredential()
    {
        var team = TeamId.New();
        var project = WithAccess(team);

        var result = project.LinkRepository(Url(), Branch(), null, Role.Member, Teams(team));

        Assert.True(result.IsSuccess);
        Assert.Null(project.RepositoryLink!.Credential);
    }

    [Fact]
    public void LinkAsMemberWithoutAccessFails()
    {
        var project = WithAccess(TeamId.New());

        var result = project.LinkRepository(Url(), Branch(), null, Role.Member, Teams(TeamId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NoAccess, result.Error);
        Assert.Null(project.RepositoryLink);
    }

    [Fact]
    public void LinkTwiceFails()
    {
        var project = WithLink();

        var result = project.LinkRepository(Url("https://github.com/org/other"), Branch(), null, Role.Admin, []);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.RepositoryAlreadyLinked, result.Error);
        Assert.Equal(Url(), project.RepositoryLink!.Url);
    }

    [Fact]
    public void LinkRejectsNullArguments()
    {
        var project = NewProject();

        Assert.Throws<ArgumentNullException>(() => project.LinkRepository(null!, Branch(), null, Role.Admin, []));
        Assert.Throws<ArgumentNullException>(() => project.LinkRepository(Url(), null!, null, Role.Admin, []));
        Assert.Throws<ArgumentNullException>(() => project.LinkRepository(Url(), Branch(), null, Role.Admin, null!));
    }

    [Fact]
    public void UpdateReplacesValuesAndKeepsLinkIdentity()
    {
        var team = TeamId.New();
        var project = WithLink(team);
        var id = project.RepositoryLink!.Id;
        var other = Url("https://github.com/org/other.git");

        var result = project.UpdateRepositoryLink(other, Branch("develop"), null, Role.Member, Teams(team));

        Assert.True(result.IsSuccess);
        Assert.Equal(id, project.RepositoryLink.Id);
        Assert.Equal(other, project.RepositoryLink.Url);
        Assert.Equal(Branch("develop"), project.RepositoryLink.DefaultBranch);
        Assert.Null(project.RepositoryLink.Credential);
    }

    [Fact]
    public void UpdateWithSameUrlKeepsLastSyncedAt()
    {
        var project = WithLink();
        project.RecordSync(Now);

        project.UpdateRepositoryLink(Url(), Branch("develop"), null, Role.Admin, []);

        Assert.Equal(Now, project.RepositoryLink!.LastSyncedAt);
    }

    [Fact]
    public void UpdateWithNewUrlResetsLastSyncedAt()
    {
        var project = WithLink();
        project.RecordSync(Now);

        project.UpdateRepositoryLink(Url("https://github.com/org/other.git"), Branch(), null, Role.Admin, []);

        Assert.Null(project.RepositoryLink!.LastSyncedAt);
    }

    [Fact]
    public void UpdateWithoutLinkFails()
    {
        var result = NewProject().UpdateRepositoryLink(Url(), Branch(), null, Role.Admin, []);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.RepositoryNotLinked, result.Error);
    }

    [Fact]
    public void UpdateAsMemberWithoutAccessFailsAndKeepsLink()
    {
        var project = WithLink();

        var result = project.UpdateRepositoryLink(
            Url("https://github.com/org/other.git"), Branch(), null, Role.Member, Teams(TeamId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NoAccess, result.Error);
        Assert.Equal(Url(), project.RepositoryLink!.Url);
    }

    [Fact]
    public void UpdateRejectsNullArguments()
    {
        var project = WithLink();

        Assert.Throws<ArgumentNullException>(() => project.UpdateRepositoryLink(null!, Branch(), null, Role.Admin, []));
        Assert.Throws<ArgumentNullException>(() => project.UpdateRepositoryLink(Url(), null!, null, Role.Admin, []));
    }

    [Fact]
    public void UnlinkAsAdminRemovesLink()
    {
        var project = WithLink();

        var result = project.UnlinkRepository(Role.Admin, []);

        Assert.True(result.IsSuccess);
        Assert.Null(project.RepositoryLink);
    }

    [Fact]
    public void UnlinkAsMemberWithAccessRemovesLink()
    {
        var team = TeamId.New();
        var project = WithLink(team);

        var result = project.UnlinkRepository(Role.Member, Teams(team));

        Assert.True(result.IsSuccess);
        Assert.Null(project.RepositoryLink);
    }

    [Fact]
    public void UnlinkAsMemberWithoutAccessFailsAndKeepsLink()
    {
        var project = WithLink();

        var result = project.UnlinkRepository(Role.Member, Teams(TeamId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NoAccess, result.Error);
        Assert.NotNull(project.RepositoryLink);
    }

    [Fact]
    public void UnlinkWithoutLinkFails()
    {
        var result = NewProject().UnlinkRepository(Role.Admin, []);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.RepositoryNotLinked, result.Error);
    }

    [Fact]
    public void UnlinkRejectsNullTeams()
    {
        Assert.Throws<ArgumentNullException>(() => WithLink().UnlinkRepository(Role.Admin, null!));
    }

    [Fact]
    public void RelinkAfterUnlinkSucceeds()
    {
        var project = WithLink();
        project.UnlinkRepository(Role.Admin, []);

        var result = project.LinkRepository(Url(), Branch(), null, Role.Admin, []);

        Assert.True(result.IsSuccess);
    }

    [Fact]
    public void RecordSyncSetsLastSyncedAt()
    {
        var project = WithLink();

        var result = project.RecordSync(Now);

        Assert.True(result.IsSuccess);
        Assert.Equal(Now, project.RepositoryLink!.LastSyncedAt);
    }

    [Fact]
    public void RecordSyncWithoutLinkFails()
    {
        var result = NewProject().RecordSync(Now);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.RepositoryNotLinked, result.Error);
    }
}
