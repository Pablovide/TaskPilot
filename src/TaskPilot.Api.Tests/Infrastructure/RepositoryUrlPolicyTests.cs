using Microsoft.Extensions.Options;
using TaskPilot.Domain.Projects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Api.Tests.Infrastructure;

public sealed class RepositoryUrlPolicyTests
{
    private static RepositoryUrlPolicy Create(string allowed) => new(Options.Create(new GitOptions { AllowedHosts = allowed }));

    [Theory]
    [InlineData("git.example.com", "https://git.example.com/org/repo.git", true)]
    [InlineData("git.example.com", "https://GIT.EXAMPLE.COM/org/repo.git", true)]
    [InlineData("git.example.com", "https://other.example.com/org/repo.git", false)]
    [InlineData("git.example.com", "https://git.example.com./org/repo.git", false)]
    [InlineData("127.0.0.1", "https://127.0.0.1/org/repo.git", true)]
    public void EnforcesConfiguredExactHosts(string allowed, string text, bool expected)
    {
        var url = RepositoryUrl.Create(text);
        Assert.True(url.IsSuccess);
        var result = Create(allowed).EnsureAllowed(url.Value);
        Assert.Equal(expected, result.IsSuccess);
        if (!expected) Assert.Equal(ProjectErrors.RepositoryHostNotAllowed, result.Error);
    }
}
