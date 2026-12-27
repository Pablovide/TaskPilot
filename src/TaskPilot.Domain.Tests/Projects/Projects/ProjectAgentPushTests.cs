using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using static TaskPilot.Domain.Tests.Projects.Projects.ProjectBuilder;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public sealed class ProjectAgentPushTests
{
    private const string SameHostOtherPath = "https://github.com/org/other.git";
    private const string OtherHost = "https://gitlab.com/org/repo.git";

    private static Project PushEnabled()
    {
        var project = NewProject();
        Assert.True(project.LinkRepository(Url(), Branch(), Secret(), Role.Admin, [], allowAgentPush: true).IsSuccess);
        Assert.True(project.RepositoryLink!.AllowAgentPush);
        return project;
    }

    private static Result<bool> Update(Project project, bool? allow, string? url = null, RepositoryCredentialUpdate? credential = null) =>
        project.UpdateRepositoryLink(url is null ? Url() : Url(url), Branch(), credential ?? RepositoryCredentialUpdate.Keep, Role.Admin, [], allow);

    [Fact]
    public void ExistingLinksDoNotAllowPush()
    {
        var project = WithLink();

        Assert.False(project.RepositoryLink!.AllowAgentPush);
        Assert.False(Update(project, null).Value);
        Assert.False(project.RepositoryLink.AllowAgentPush);
    }

    [Fact]
    public void EnablingPushWithoutACredentialIsRefused()
    {
        var unlinked = NewProject();
        Assert.Equal(ProjectErrors.AgentPushNeedsCredential, unlinked.LinkRepository(Url(), Branch(), null, Role.Admin, [], true).Error);
        Assert.Null(unlinked.RepositoryLink);

        var project = NewProject();
        Assert.True(project.LinkRepository(Url(), Branch(), null, Role.Admin, []).IsSuccess);
        Assert.Equal(ProjectErrors.AgentPushNeedsCredential, Update(project, true).Error);

        // The credential goes in the same request: nothing of the refused update is applied.
        var withToken = WithLink();
        Assert.Equal(ProjectErrors.AgentPushNeedsCredential, Update(withToken, true, credential: RepositoryCredentialUpdate.Clear).Error);
        Assert.Equal((Secret(), false), (withToken.RepositoryLink!.Credential, withToken.RepositoryLink.AllowAgentPush));

        // A token in the same request is enough.
        Assert.True(Update(project, true, credential: RepositoryCredentialUpdate.Replace(Secret())).IsSuccess);
        Assert.True(project.RepositoryLink!.AllowAgentPush);
    }

    [Fact]
    public void TheSwitchAloneNeedsNoSyncAndAnAbsentValueKeepsIt()
    {
        var project = WithLink();

        Assert.False(Update(project, true).Value);
        Assert.True(project.RepositoryLink!.AllowAgentPush);
        Assert.False(Update(project, null).Value);
        Assert.True(project.RepositoryLink.AllowAgentPush);
        Assert.True(Update(project, null, credential: RepositoryCredentialUpdate.Replace(Secret("new"))).Value);
        Assert.True(project.RepositoryLink.AllowAgentPush);
        Assert.False(Update(project, false).Value);
        Assert.False(project.RepositoryLink.AllowAgentPush);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    [InlineData(false)]
    public void ChangingTheUrlTurnsPushOff(bool? requested)
    {
        var project = PushEnabled();

        Assert.True(Update(project, requested, SameHostOtherPath).Value);

        Assert.False(project.RepositoryLink!.AllowAgentPush);
        Assert.Equal(Secret(), project.RepositoryLink.Credential);
        Assert.False(Update(project, true, SameHostOtherPath).Value);
        Assert.True(project.RepositoryLink.AllowAgentPush);
    }

    [Theory]
    [InlineData(null)]
    [InlineData(true)]
    public void RemovingTheCredentialTurnsPushOff(bool? requested)
    {
        var project = PushEnabled();

        Assert.True(Update(project, requested, credential: RepositoryCredentialUpdate.Clear).Value);

        Assert.Null(project.RepositoryLink!.Credential);
        Assert.False(project.RepositoryLink.AllowAgentPush);
    }

    [Fact]
    public void ANewAuthorityWithAKeptTokenTurnsPushOff()
    {
        var project = PushEnabled();

        Assert.True(Update(project, true, OtherHost).Value);

        Assert.Null(project.RepositoryLink!.Credential);
        Assert.False(project.RepositoryLink.AllowAgentPush);
        Assert.Equal(ProjectErrors.AgentPushNeedsCredential, Update(project, true, OtherHost).Error);
    }
}
