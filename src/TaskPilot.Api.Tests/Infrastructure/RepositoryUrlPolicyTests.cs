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
    [InlineData("git.example.com", "https://git.example.com:443/org/repo.git", true)]
    [InlineData("git.example.com", "https://git.example.com:22/org/repo.git", false)]
    [InlineData("git.example.com", "https://git.example.com:8080/org/repo.git", false)]
    [InlineData("git.example.com:8443", "https://git.example.com:8443/org/repo.git", true)]
    [InlineData("GIT.Example.com:8443", "https://git.example.com:8443/org/repo.git", true)]
    [InlineData("git.example.com:8443", "https://git.example.com:8444/org/repo.git", false)]
    [InlineData("git.example.com:8443", "https://git.example.com/org/repo.git", false)]
    [InlineData("git.example.com:443", "https://git.example.com/org/repo.git", true)]
    [InlineData("other.example.com:8443", "https://git.example.com:8443/org/repo.git", false)]
    [InlineData("[2606:4700::1111]:8443", "https://[2606:4700::1111]:8443/org/repo.git", true)]
    [InlineData("2606:4700::1111", "https://[2606:4700::1111]:8443/org/repo.git", false)]
    public void EnforcesConfiguredExactHosts(string allowed, string text, bool expected)
    {
        var url = RepositoryUrl.Create(text);
        Assert.True(url.IsSuccess);
        var result = Create(allowed).EnsureAllowed(url.Value);
        Assert.Equal(expected, result.IsSuccess);
        if (!expected) Assert.Equal(ProjectErrors.RepositoryHostNotAllowed, result.Error);
    }
}
