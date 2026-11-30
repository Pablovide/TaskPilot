using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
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

        var result = project.UpdateRepositoryLink(other, Branch("develop"), RepositoryCredentialUpdate.Clear, Role.Member, Teams(team));

        Assert.True(result.IsSuccess);
        Assert.Equal(id, project.RepositoryLink.Id);
        Assert.Equal(other, project.RepositoryLink.Url);
        Assert.Equal(Branch("develop"), project.RepositoryLink.DefaultBranch);
        Assert.Null(project.RepositoryLink.Credential);
    }

    [Fact]
    public void UpdateKeepingTheCredentialKeepsTheStoredOne()
    {
        var project = WithLink();

        var result = project.UpdateRepositoryLink(Url(), Branch("develop"), RepositoryCredentialUpdate.Keep, Role.Admin, []);

        Assert.True(result.IsSuccess);
        Assert.Equal(Secret(), project.RepositoryLink!.Credential);
    }

    [Fact]
    public void UpdateReplacingTheCredentialStoresTheNewOne()
    {
        var project = WithLink();

        var result = project.UpdateRepositoryLink(
            Url(), Branch(), RepositoryCredentialUpdate.Replace(Secret("other")), Role.Admin, []);

        Assert.True(result.Value);
        Assert.Equal(Secret("other"), project.RepositoryLink!.Credential);
    }

    [Fact]
    public void UpdateClearingTheCredentialRemovesIt()
    {
        var project = WithLink();

        var result = project.UpdateRepositoryLink(Url(), Branch(), RepositoryCredentialUpdate.Clear, Role.Admin, []);

        Assert.True(result.Value);
        Assert.Null(project.RepositoryLink!.Credential);
    }

    [Fact]
    public void ReplaceRejectsANullCredential() =>
        Assert.Throws<ArgumentNullException>(() => RepositoryCredentialUpdate.Replace(null!));

    [Fact]
    public void UpdateThatChangesNothingReportsNoChange()
    {
        var project = WithLink();

        var result = project.UpdateRepositoryLink(Url(), Branch(), RepositoryCredentialUpdate.Keep, Role.Admin, []);

        Assert.False(result.Value);
    }

    [Fact]
    public void ClearingAnAbsentCredentialReportsNoChange()
    {
        var project = NewProject();
        project.LinkRepository(Url(), Branch(), null, Role.Admin, []);

        var result = project.UpdateRepositoryLink(Url(), Branch(), RepositoryCredentialUpdate.Clear, Role.Admin, []);

        Assert.False(result.Value);
    }

    [Theory]
    [InlineData("https://github.com/org/other.git", "main")]
    [InlineData("https://github.com/org/repo.git", "develop")]
    public void ChangingUrlOrBranchReportsAChange(string url, string branch)
    {
        var result = WithLink().UpdateRepositoryLink(Url(url), Branch(branch), RepositoryCredentialUpdate.Keep, Role.Admin, []);

        Assert.True(result.Value);
    }

    [Fact]
    public void UpdateWithoutLinkFails()
    {
        var result = NewProject().UpdateRepositoryLink(Url(), Branch(), RepositoryCredentialUpdate.Keep, Role.Admin, []);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.RepositoryNotLinked, result.Error);
    }

    [Fact]
    public void UpdateAsMemberWithoutAccessFailsAndKeepsLink()
    {
        var project = WithLink();

        var result = project.UpdateRepositoryLink(
            Url("https://github.com/org/other.git"), Branch(), RepositoryCredentialUpdate.Keep, Role.Member, Teams(TeamId.New()));

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.NoAccess, result.Error);
        Assert.Equal(Url(), project.RepositoryLink!.Url);
    }

    [Fact]
    public void UpdateRejectsNullArguments()
    {
        var project = WithLink();

        Assert.Throws<ArgumentNullException>(() => project.UpdateRepositoryLink(null!, Branch(), RepositoryCredentialUpdate.Keep, Role.Admin, []));
        Assert.Throws<ArgumentNullException>(() => project.UpdateRepositoryLink(Url(), null!, RepositoryCredentialUpdate.Keep, Role.Admin, []));
        Assert.Throws<ArgumentNullException>(() => project.UpdateRepositoryLink(Url(), Branch(), null!, Role.Admin, []));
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
    public void UnlinkDiscardsTheCredential()
    {
        var project = WithLink();
        project.UnlinkRepository(Role.Admin, []);

        project.LinkRepository(Url(), Branch(), null, Role.Admin, []);

        Assert.Null(project.RepositoryLink!.Credential);
    }
}
