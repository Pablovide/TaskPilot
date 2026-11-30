using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class RepositoryUrlTests
{
    [Theory]
    [InlineData("https://github.com/org/repo.git")]
    [InlineData("https://gitlab.com/group/sub/repo")]
    [InlineData("https://git.example.com:8443/org/repo.git")]
    [InlineData("HTTPS://GitHub.com/org/repo")]
    [InlineData("https://github.com./org/repo")]
    [InlineData("https://127.0.0.1/org/repo")]
    [InlineData("https://[::1]/org/repo")]
    [InlineData("https://github.com/org/re@po")]
    public void CreateHttpsUrlSucceedsWhateverTheHost(string url)
    {
        // Which hosts are allowed is IRepositoryUrlPolicy's decision (G2), including trailing dots and IP literals.
        var result = RepositoryUrl.Create(url);

        Assert.True(result.IsSuccess);
        Assert.Equal(new Uri(url), result.Value.Value);
        Assert.Equal(new Uri(url).ToString(), result.Value.ToString());
    }

    [Theory]
    [InlineData("http://github.com/org/repo")]
    [InlineData("ssh://git@github.com/org/repo.git")]
    [InlineData("git://example.com/repo.git")]
    [InlineData("git@github.com:org/repo.git")]
    [InlineData("deploy@10.0.0.1:repo.git")]
    [InlineData("ftp://example.com/repo")]
    [InlineData("file:///tmp/repo")]
    public void CreateWithAnotherSchemeFailsWithSchemeNotAllowed(string url)
    {
        var result = RepositoryUrl.Create(url);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.RepositoryUrlSchemeNotAllowed, result.Error);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not a url")]
    [InlineData("github.com/org/repo")]
    [InlineData("/srv/git/repo")]
    [InlineData("https://")]
    [InlineData("https://user@github.com/org/repo")]
    [InlineData("https://user:fake-token@github.com/org/repo")]
    [InlineData("https://:fake-token@github.com/org/repo")]
    [InlineData("https://@github.com/org/repo")]
    [InlineData("https://github.com/org/repo?token=fake")]
    [InlineData("https://github.com/org/repo?")]
    [InlineData("https://github.com/org/repo#main")]
    [InlineData("https://github.com/org/repo#")]
    public void CreateInvalidUrlFails(string? url)
    {
        var result = RepositoryUrl.Create(url);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.RepositoryUrlInvalid, result.Error);
    }
}
