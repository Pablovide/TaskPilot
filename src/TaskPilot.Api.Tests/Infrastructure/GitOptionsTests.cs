using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Api.Tests.Infrastructure;

public sealed class GitOptionsTests
{
    private static GitOptions Bind(params (string Key, string Value)[] settings)
    {
        var configuration = new ConfigurationBuilder()
            .AddInMemoryCollection(settings.ToDictionary(s => "Git:" + s.Key, s => (string?)s.Value))
            .Build();
        using var provider = new ServiceCollection().AddGitOptions(configuration).BuildServiceProvider();
        return provider.GetRequiredService<IOptions<GitOptions>>().Value;
    }

    [Fact]
    public void WithoutConfigurationTheDefaultsAreValid()
    {
        var options = Bind();

        Assert.Equal(["github.com", "gitlab.com", "bitbucket.org"], options.AllowedHostList);
        Assert.True(Path.IsPathFullyQualified(options.ClonesRoot));
        Assert.Equal(TimeSpan.FromSeconds(300), options.SyncTimeout);
        Assert.Equal(TimeSpan.FromSeconds(120), options.PushTimeout);
        Assert.Equal("agent@taskpilot.invalid", options.CommitEmail);
        Assert.Equal(500L * 1024 * 1024, options.MaxRepositorySizeBytes);
    }

    [Fact]
    public void ConfiguredHostsReplaceTheDefaultsAndAreTrimmed()
    {
        var options = Bind(("AllowedHosts", " git.example.com , localhost,"));

        Assert.Equal(["git.example.com", "localhost"], options.AllowedHostList);
    }

    [Fact]
    public void HostAndPortEntriesAndTheLongestTimeoutAreValid()
    {
        var options = Bind(("AllowedHosts", "git.example.com:8443,[2606:4700::1111]:8443,github.com"), ("SyncTimeoutSeconds", "1500"));

        Assert.Equal(3, options.AllowedHostList.Count);
        Assert.Equal(TimeSpan.FromSeconds(1500), options.SyncTimeout);
    }

    [Fact]
    public void TheLongestPushTimeoutAndAnotherCommitEmailAreValid()
    {
        var options = Bind(("PushTimeoutSeconds", "600"), ("CommitEmail", "agents+bot@example.com"));

        Assert.Equal(TimeSpan.FromSeconds(600), options.PushTimeout);
        Assert.Equal("agents+bot@example.com", options.CommitEmail);
    }

    [Theory]
    [InlineData("AllowedHosts", "")]
    [InlineData("AllowedHosts", " , ")]
    [InlineData("AllowedHosts", "https://github.com")]
    [InlineData("AllowedHosts", "github.com:0")]
    [InlineData("AllowedHosts", "github.com:65536")]
    [InlineData("AllowedHosts", "github.com:")]
    [InlineData("AllowedHosts", "github.com:+443")]
    [InlineData("AllowedHosts", "github.com:443/path")]
    [InlineData("AllowedHosts", ":443")]
    [InlineData("AllowedHosts", "*.github.com")]
    [InlineData("AllowedHosts", "github.com;gitlab.com")]
    [InlineData("ClonesRoot", "")]
    [InlineData("ClonesRoot", "relative/repos")]
    [InlineData("SyncTimeoutSeconds", "0")]
    [InlineData("SyncTimeoutSeconds", "1501")]
    [InlineData("PushTimeoutSeconds", "0")]
    [InlineData("PushTimeoutSeconds", "601")]
    [InlineData("CommitEmail", "")]
    [InlineData("CommitEmail", "agent")]
    [InlineData("CommitEmail", "Agent <agent@example.com>")]
    [InlineData("CommitEmail", "<agent@example.com>")]
    [InlineData("CommitEmail", "a@example.com,b@example.com")]
    [InlineData("CommitEmail", "a@example.com b@example.com")]
    [InlineData("CommitEmail", "agent@example.com\ncommitter x")]
    [InlineData("CommitEmail", "\"a>b\"@example.com")]
    [InlineData("MaxRepositorySizeMB", "0")]
    public void AnInvalidValueIsRefused(string key, string value) =>
        Assert.Throws<OptionsValidationException>(() => Bind((key, value)));
}
