using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using TaskPilot.Api.Tests.Infrastructure.Git.Push;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Api.Tests.Infrastructure.Git;

/// <summary><c>Git__TestHosts</c> (G9, ADR 0166): what it opens, and that it opens nothing else and nowhere else.</summary>
public sealed class GitTestHostsTests : IAsyncLifetime, IDisposable
{
    private readonly TempFolder folder = new();
    private readonly FakeResolver resolver = new() { Answer = _ => [IPAddress.Loopback] };
    private GitHttpServer server = null!;

    public async Task InitializeAsync() => server = await GitHttpServer.StartAsync();

    public async Task DisposeAsync() => await server.DisposeAsync();

    public void Dispose() => folder.Dispose();

    private string Entry => $"{GitHttpServer.Host}:{server.Port}";

    private string Write(string pem)
    {
        var path = Path.Combine(folder.Path, Guid.NewGuid().ToString("N") + ".pem");
        File.WriteAllText(path, pem);
        return path;
    }

    private static IConfiguration Configuration(string? environment, params (string Key, string? Value)[] values) =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(values.Append(("environment", environment)).Select(v => new KeyValuePair<string, string?>(v.Item1, v.Item2)))
            .Build();

    private GitTestHosts Hosts(string? hosts = null, string? authority = null, string? apis = null) =>
        GitTestHosts.FromConfiguration(Configuration(
            "Development",
            (GitTestHosts.HostsKey, hosts ?? Entry),
            (GitTestHosts.CertificateAuthorityKey, authority ?? Write(server.CertificatePem)),
            (GitTestHosts.ApisKey, apis)));

    private async Task<HttpStatusCode> GetAsync(GitTestHosts hosts, string address)
    {
        using var http = new HttpMessageInvoker(new GitHostConnections(resolver, hosts).CreateHandler());
        using var request = new HttpRequestMessage(HttpMethod.Get, address);
        using var response = await http.SendAsync(request, new CancellationTokenSource(TimeSpan.FromSeconds(30)).Token);
        return response.StatusCode;
    }

    private static bool IsAllowed(GitTestHosts hosts, string url) =>
        new RepositoryUrlPolicy(Options.Create(new GitOptions()), hosts).EnsureAllowed(RepositoryUrl.Create(url).Value).IsSuccess;

    [Theory]
    [InlineData("TaskPilot.Api", "Production")]
    [InlineData("TaskPilot.Api", "Staging")]
    [InlineData("TaskPilot.Api", "")]
    [InlineData("TaskPilot.Worker", "Production")]
    [InlineData("TaskPilot.Worker", "Staging")]
    [InlineData("TaskPilot.Worker", "")]
    public async Task TestHostsStopTheStartOutsideDevelopment(string host, string environment)
    {
        // The real program, as a process: it must end by itself, before it connects to or listens on anything.
        var output = new DirectoryInfo(AppContext.BaseDirectory);
        var program = Path.Combine(output.Parent!.Parent!.Parent!.Parent!.FullName, host, "bin", output.Parent.Name, output.Name, host + ".dll");
        Assert.True(File.Exists(program), $"Build the solution first: {program}");
        var start = new ProcessStartInfo("dotnet", [program])
        {
            WorkingDirectory = folder.Path,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
        };
        start.Environment.Remove("DOTNET_ENVIRONMENT");
        start.Environment.Remove("ASPNETCORE_ENVIRONMENT");
        if (environment.Length > 0)
        {
            start.Environment["ASPNETCORE_ENVIRONMENT"] = environment;
        }

        start.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:0";
        start.Environment["ConnectionStrings__TaskPilot"] = "Host=127.0.0.1;Port=1;Database=x;Username=x;Password=x";
        start.Environment["Secrets__EncryptionKey"] = Convert.ToBase64String(new byte[32]);
        start.Environment["Jwt__SigningKey"] = new string('k', 64);
        start.Environment["Messaging__RabbitMq__Host"] = "127.0.0.1";
        start.Environment["Messaging__RabbitMq__Port"] = "1";
        start.Environment["Git__TestHosts"] = Entry;

        using var process = Process.Start(start)!;
        var error = process.StandardError.ReadToEndAsync();
        var log = process.StandardOutput.ReadToEndAsync();
        using var limit = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await process.WaitForExitAsync(limit.Token);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            Assert.Fail("The host started: " + await log);
        }

        Assert.NotEqual(0, process.ExitCode);
        Assert.Contains("Git:TestHosts", await error, StringComparison.Ordinal);
        Assert.Contains("refused outside Development", await error, StringComparison.Ordinal);
        Assert.DoesNotContain("Now listening", await log, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(GitTestHosts.HostsKey)]
    [InlineData(GitTestHosts.CertificateAuthorityKey)]
    [InlineData(GitTestHosts.ApisKey)]
    public void EveryTestOptionIsRefusedWhenAnyNameOfTheEnvironmentIsNotDevelopment(string key)
    {
        foreach (var environment in new[] { null, "", "Production", "Developmen", "Test" })
        {
            Assert.Throws<InvalidOperationException>(() => GitTestHosts.FromConfiguration(Configuration(environment, (key, "x"))));
        }

        Assert.Throws<InvalidOperationException>(() => GitTestHosts.FromConfiguration(
            Configuration("Development", (key, "x"), ("ASPNETCORE_ENVIRONMENT", "Production"))));
        Assert.Throws<InvalidOperationException>(() => new ServiceCollection().AddGitOptions(Configuration("Production", (key, "x"))));
    }

    [Fact]
    public async Task TestHostsAllowOnlyTheExactEntry()
    {
        var hosts = Hosts();

        Assert.True(IsAllowed(hosts, $"https://{Entry}/repo.git"));
        Assert.True(IsAllowed(hosts, $"https://GIT.example.com:{server.Port}/repo.git"));
        Assert.True(IsAllowed(hosts, "https://github.com/org/repo.git"));
        Assert.Equal(HttpStatusCode.Unauthorized, await GetAsync(hosts, $"https://{Entry}/repo.git"));

        var others = new[] { $"{GitHttpServer.Host}:{server.Port - 1}", GitHttpServer.Host, $"x.{Entry}", $"127.0.0.1:{server.Port}", $"localhost:{server.Port}" };
        var before = server.Requests.Count;
        foreach (var other in others)
        {
            Assert.False(IsAllowed(hosts, $"https://{other}/repo.git"), other);
            // The filter is there for every other host, even on the same address.
            var error = await Assert.ThrowsAnyAsync<HttpRequestException>(() => GetAsync(hosts, $"https://{other}/repo.git"));
            Assert.True(PinnedHttpsSubtransport.IsHostRefusal(error), other);
        }

        Assert.False(IsAllowed(hosts, $"https://{GitHttpServer.Host}.:{server.Port}/repo.git"));
        Assert.Equal(before, server.Requests.Count);
    }

    [Fact]
    public async Task TestHostsKeepTheCertificateCheck()
    {
        await using var stranger = await GitHttpServer.StartAsync();

        // Another authority: the chain is refused.
        var chain = await Assert.ThrowsAnyAsync<HttpRequestException>(
            () => GetAsync(Hosts(authority: Write(stranger.CertificatePem)), $"https://{Entry}/repo.git"));
        Assert.Equal(HttpRequestError.SecureConnectionError, chain.HttpRequestError);

        // The right authority, but a certificate for another name.
        var other = $"other.example.com:{server.Port}";
        var name = await Assert.ThrowsAnyAsync<HttpRequestException>(() => GetAsync(Hosts(hosts: other), $"https://{other}/repo.git"));
        Assert.Equal(HttpRequestError.SecureConnectionError, name.HttpRequestError);

        Assert.Empty(server.Requests);
    }

    [Fact]
    public async Task ATestHostDoesNotFollowRedirects()
    {
        server.Intercept(GitOperation.Other, context =>
        {
            context.Response.Redirect("https://github.com/");
            return Task.FromResult(true);
        });
        using var http = new HttpMessageInvoker(new GitHostConnections(resolver, Hosts()).CreateHandler());
        using var request = new HttpRequestMessage(HttpMethod.Get, $"https://{Entry}/x");
        request.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue(
            "Basic", Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(GitHttpServer.UserName + ":" + GitHttpServer.Token)));

        using var response = await http.SendAsync(request, CancellationToken.None);

        Assert.Equal(HttpStatusCode.Found, response.StatusCode);
        Assert.Equal([GitHttpServer.Host], resolver.Asked);
    }

    [Fact]
    public void ATestHostNamesTheApiThatStandsInForAVendor()
    {
        var connections = new GitHostConnections(resolver, Hosts(apis: $"{Entry}|gitlab|https://{Entry}/gitlab/api/v4"));

        Assert.Equal(
            new GitHostApi(GitHostVendor.GitLab, new Uri($"https://{Entry}/gitlab/api/v4")),
            connections.FindTestApi(RepositoryUrl.Create($"https://{Entry}/org/repo.git").Value));
        Assert.Null(connections.FindTestApi(RepositoryUrl.Create("https://gitlab.com/org/repo.git").Value));
    }

    [Theory]
    [InlineData("git.example.com", null, null)]
    [InlineData("https://git.example.com:1", null, null)]
    [InlineData("*:8443", null, null)]
    [InlineData("git.example.com:0", null, null)]
    [InlineData("", null, null)]
    [InlineData(null, "relative.pem", null)]
    [InlineData(null, "C:/missing/ca.pem", null)]
    [InlineData(null, null, "git.example.com:1|github|https://git.example.com:1")]
    [InlineData(null, null, "ENTRY|gitea|https://ENTRY")]
    [InlineData(null, null, "ENTRY|7|https://ENTRY")]
    [InlineData(null, null, "ENTRY|github|http://ENTRY")]
    [InlineData(null, null, "ENTRY|github|https://api.github.com")]
    [InlineData(null, null, "ENTRY|github")]
    public void AnInvalidValueIsRefused(string? hosts, string? authority, string? apis) =>
        Assert.Throws<InvalidOperationException>(() => Hosts(hosts, authority, apis?.Replace("ENTRY", Entry, StringComparison.Ordinal)));

    [Theory]
    [InlineData("Production")]
    [InlineData("Development")]
    [InlineData(null)]
    public void WithoutTestHostsNothingChanges(string? environment)
    {
        var log = new RecordingLogger<GitTestHosts>();
        var configuration = Configuration(environment, (GitTestHosts.HostsKey, " "), (GitTestHosts.ApisKey, null));
        using var provider = new ServiceCollection()
            .AddGitOptions(configuration)
            .AddRepositoryCloneStore()
            .AddSingleton<IRepositoryUrlPolicy, RepositoryUrlPolicy>()
            .AddSingleton<ILogger<GitTestHosts>>(log)
            .BuildServiceProvider();

        Assert.Same(GitTestHosts.None, provider.GetRequiredService<GitTestHosts>());
        provider.WarnAboutGitTestHosts();
        Assert.Empty(log.Lines);
        // The product's handler itself, without a router and with the default certificate check.
        using var handler = Assert.IsType<SocketsHttpHandler>(provider.GetRequiredService<IGitHostConnections>().CreateHandler());
        Assert.Null(handler.SslOptions.CertificateChainPolicy);
        Assert.Null(handler.SslOptions.RemoteCertificateValidationCallback);
        var policy = provider.GetRequiredService<IRepositoryUrlPolicy>();
        Assert.True(policy.EnsureAllowed(RepositoryUrl.Create("https://github.com/o/r").Value).IsSuccess);
        Assert.True(policy.EnsureAllowed(RepositoryUrl.Create($"https://{Entry}/o/r").Value).IsFailure);
    }

    [Fact]
    public void TestHostsAreAnnouncedOnceAtTheStart()
    {
        var log = new RecordingLogger<GitTestHosts>();
        using var provider = new ServiceCollection().AddSingleton(Hosts()).AddSingleton<ILogger<GitTestHosts>>(log).BuildServiceProvider();

        provider.WarnAboutGitTestHosts();

        Assert.Contains(Entry, Assert.Single(log.Lines), StringComparison.Ordinal);
    }
}
