using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Domain.Tests.Projects.Projects;

public class RepositoryUrlTests
{
    [Theory]
    [InlineData("https://github.com/org/repo.git")]
    [InlineData("http://git.local/org/repo")]
    [InlineData("ssh://git@github.com/org/repo.git")]
    [InlineData("git://example.com/repo.git")]
    [InlineData("HTTPS://GitHub.com/org/repo")]
    public void CreateValidUrlSucceeds(string url)
    {
        var result = RepositoryUrl.Create(url);

        Assert.True(result.IsSuccess);
        Assert.Equal(new Uri(url), result.Value.Value);
        Assert.Equal(new Uri(url).ToString(), result.Value.ToString());
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not a url")]
    [InlineData("github.com/org/repo")]
    [InlineData("git@github.com:org/repo.git")]
    [InlineData("ftp://example.com/repo")]
    [InlineData("file:///tmp/repo")]
    public void CreateInvalidUrlFails(string? url)
    {
        var result = RepositoryUrl.Create(url);

        Assert.True(result.IsFailure);
        Assert.Equal(ProjectErrors.RepositoryUrlInvalid, result.Error);
    }
}
