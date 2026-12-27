using System.Net;
using System.Text.Json;
using TaskPilot.Api.Tests.Infrastructure;

namespace TaskPilot.Api.Tests.Http;

public sealed class RepositoryHttpTests : IAsyncLifetime
{
    private RepositoryApiHarness _h = null!;

    private string Admin { get; set; } = string.Empty;
    private Guid ProjectId => _h.ProjectId;

    public async Task InitializeAsync()
    {
        _h = await RepositoryApiHarness.StartAsync();
        Admin = AiProviderHarness.Token(Guid.NewGuid(), "Admin");
    }
    public Task DisposeAsync() => _h.DisposeAsync().AsTask();

    private async Task<(HttpResponseMessage Response, string Body)> Send(HttpMethod method, string suffix, string? json = null)
    {
        var response = await _h.Client.SendAsync(AiProviderHarness.Request(method, $"projects/{ProjectId}/repository{suffix}", Admin, json));
        return (response, await response.Content.ReadAsStringAsync());
    }

    private static JsonElement Parse(string body) => JsonElement.Parse(body);

    [Fact]
    public async Task AllSixActionsReturnContractStatusesAndLocations()
    {
        var (link, linkBody) = await Send(HttpMethod.Post, "", """{"url":"https://github.com/org/repo.git","defaultBranch":"main"}""");
        Assert.True(link.StatusCode == HttpStatusCode.Created, linkBody);
        Assert.Equal($"/api/v1/projects/{ProjectId}/repository", link.Headers.Location?.PathAndQuery);
        Assert.Equal("Queued", Parse(linkBody).GetProperty("syncStatus").GetString());

        var (secondLink, secondBody) = await Send(HttpMethod.Post, "", """{"url":"https://github.com/org/repo.git","defaultBranch":"main"}""");
        Assert.Equal(HttpStatusCode.Conflict, secondLink.StatusCode);
        Assert.Equal("Projects.RepositoryAlreadyLinked", Parse(secondBody).GetProperty("code").GetString());

        var (get, getBody) = await Send(HttpMethod.Get, "");
        Assert.Equal(HttpStatusCode.OK, get.StatusCode);
        Assert.Equal(Parse(linkBody).GetProperty("id").GetGuid(), Parse(getBody).GetProperty("id").GetGuid());

        var (update, _) = await Send(HttpMethod.Put, "", """{"url":"https://github.com/org/repo.git","defaultBranch":"main"}""");
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);

        var (branches, branchesBody) = await Send(HttpMethod.Get, "/branches");
        Assert.Equal(HttpStatusCode.Conflict, branches.StatusCode);
        Assert.Equal("Projects.RepositoryNotSynced", Parse(branchesBody).GetProperty("code").GetString());

        var (sync, _) = await Send(HttpMethod.Post, "/sync");
        Assert.Equal(HttpStatusCode.Accepted, sync.StatusCode);
        Assert.Equal($"/api/v1/projects/{ProjectId}/repository", sync.Headers.Location?.PathAndQuery);

        var (unlink, _) = await Send(HttpMethod.Delete, "");
        Assert.Equal(HttpStatusCode.NoContent, unlink.StatusCode);
    }

    [Fact]
    public async Task RepositoryLinkApiRoundTripsAllowAgentPush()
    {
        const string link = "\"url\":\"https://github.com/org/repo.git\",\"defaultBranch\":\"main\"";

        var (refused, refusedBody) = await Send(HttpMethod.Post, "", $"{{{link},\"allowAgentPush\":true}}");
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Equal("Projects.AgentPushNeedsCredential", Parse(refusedBody).GetProperty("code").GetString());
        Assert.True(Parse(refusedBody).GetProperty("errors").TryGetProperty("allowAgentPush", out _), refusedBody);

        var (created, createdBody) = await Send(HttpMethod.Post, "", $"{{{link},\"credentials\":\"token\"}}");
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.False(Allowed(createdBody));

        Assert.True(Allowed((await Send(HttpMethod.Put, "", $"{{{link},\"allowAgentPush\":true}}")).Body));
        Assert.True(Allowed((await Send(HttpMethod.Get, "")).Body));
        Assert.True(Allowed((await Send(HttpMethod.Put, "", $"{{{link}}}")).Body));
        Assert.True(Allowed((await Send(HttpMethod.Put, "", $"{{{link},\"allowAgentPush\":null}}")).Body));
        Assert.False(Allowed((await Send(HttpMethod.Put, "", $"{{{link},\"allowAgentPush\":false}}")).Body));

        static bool Allowed(string body) => Parse(body).GetProperty("allowAgentPush").GetBoolean();
    }

    [Theory]
    [InlineData("http://github.com/o/r", "Projects.RepositoryUrlSchemeNotAllowed")]
    [InlineData("https://unlisted.example/o/r", "Projects.RepositoryHostNotAllowed")]
    [InlineData("not a url", "Projects.RepositoryUrlInvalid")]
    public async Task LinkUrlFailuresMapToTheUrlField(string url, string code)
    {
        var (response, body) = await Send(HttpMethod.Post, "", JsonSerializer.Serialize(new { url, defaultBranch = "main" }));
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var problem = Parse(body);
        Assert.Equal(code, problem.GetProperty("code").GetString());
        Assert.True(problem.GetProperty("errors").TryGetProperty("url", out _), body);
    }

    [Fact]
    public async Task InvalidBranchAndOversizedCredentialMapToTheirRequestFields()
    {
        var invalidBranch = await Send(HttpMethod.Post, "", """{"url":"https://github.com/org/repo.git","defaultBranch":"bad branch"}""");
        Assert.Equal(HttpStatusCode.BadRequest, invalidBranch.Response.StatusCode);
        Assert.Equal("Common.BranchNameInvalid", Parse(invalidBranch.Body).GetProperty("code").GetString());
        Assert.True(Parse(invalidBranch.Body).GetProperty("errors").TryGetProperty("defaultBranch", out _));

        var oversized = await Send(HttpMethod.Post, "", JsonSerializer.Serialize(new
        { url = "https://github.com/org/repo.git", defaultBranch = "main", credentials = new string('x', 1025) }));
        Assert.Equal(HttpStatusCode.BadRequest, oversized.Response.StatusCode);
        Assert.Equal("Validation.Failed", Parse(oversized.Body).GetProperty("code").GetString());
        Assert.True(Parse(oversized.Body).GetProperty("errors").TryGetProperty("credentials", out _));
    }

    [Fact]
    public async Task CredentialNeverAppearsAndOmittedKeepsWhileNullClears()
    {
        const string token = "ghp-" + "x7mQp1zV8nR4kL2sT9wB3cD6fG0hJ5aY";
        var (linked, linkBody) = await Send(HttpMethod.Post, "", JsonSerializer.Serialize(new
        { url = "https://github.com/org/repo.git", defaultBranch = "main", credentials = token }));
        Assert.Equal(HttpStatusCode.Created, linked.StatusCode);
        Assert.True(Parse(linkBody).GetProperty("hasCredentials").GetBoolean());
        Assert.DoesNotContain(token, linkBody, StringComparison.Ordinal);
        Assert.DoesNotContain("ciphertext", linkBody, StringComparison.Ordinal);

        var omitted = """{"url":"https://github.com/org/repo.git","defaultBranch":"main"}""";
        var (keep, keepBody) = await Send(HttpMethod.Put, "", omitted);
        Assert.Equal(HttpStatusCode.OK, keep.StatusCode);
        Assert.True(Parse(keepBody).GetProperty("hasCredentials").GetBoolean());
        Assert.DoesNotContain(token, keepBody, StringComparison.Ordinal);

        var cleared = """{"url":"https://github.com/org/repo.git","defaultBranch":"main","credentials":null}""";
        var (clear, clearBody) = await Send(HttpMethod.Put, "", cleared);
        Assert.Equal(HttpStatusCode.OK, clear.StatusCode);
        Assert.False(Parse(clearBody).GetProperty("hasCredentials").GetBoolean());
        Assert.DoesNotContain(token, clearBody, StringComparison.Ordinal);
        Assert.DoesNotContain("ciphertext", clearBody, StringComparison.Ordinal);

        var (_, getBody) = await Send(HttpMethod.Get, "");
        var (sync, syncBody) = await Send(HttpMethod.Post, "/sync");
        var (_, branchesBody) = await Send(HttpMethod.Get, "/branches");
        var (unlink, unlinkBody) = await Send(HttpMethod.Delete, "");
        Assert.Equal(HttpStatusCode.Accepted, sync.StatusCode);
        Assert.Equal((int)HttpStatusCode.Conflict, JsonElement.Parse(branchesBody).GetProperty("status").GetInt32());
        Assert.Equal(HttpStatusCode.NoContent, unlink.StatusCode);
        var (missing, missingBody) = await Send(HttpMethod.Get, "");
        Assert.Equal(HttpStatusCode.NotFound, missing.StatusCode);
        Assert.Equal("Projects.RepositoryNotLinked", Parse(missingBody).GetProperty("code").GetString());
        foreach (var body in new[] { linkBody, keepBody, clearBody, getBody, syncBody, branchesBody, unlinkBody, missingBody })
        {
            Assert.DoesNotContain(token, body, StringComparison.Ordinal);
            Assert.DoesNotContain("test-ciphertext", body, StringComparison.Ordinal);
        }
    }

    [Theory]
    [InlineData("123")]
    [InlineData("true")]
    [InlineData("{\"a\":1}")]
    [InlineData("[\"x\"]")]
    public async Task ANonStringCredentialIsRefusedAndTheStoredTokenStays(string credentials)
    {
        var body = "{\"url\":\"https://github.com/org/repo.git\",\"defaultBranch\":\"main\",\"credentials\":" + credentials + "}";
        var (refusedLink, refusedLinkBody) = await Send(HttpMethod.Post, "", body);
        AssertInvalidCredentials(refusedLink, refusedLinkBody);

        await Send(HttpMethod.Post, "", WithCredentials("https://github.com/org/repo.git", "fake-token"));
        var (refusedUpdate, refusedUpdateBody) = await Send(HttpMethod.Put, "", body);
        AssertInvalidCredentials(refusedUpdate, refusedUpdateBody);

        var (_, stored) = await Send(HttpMethod.Get, "");
        Assert.True(Parse(stored).GetProperty("hasCredentials").GetBoolean());

        static void AssertInvalidCredentials(HttpResponseMessage response, string problem)
        {
            Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
            Assert.Equal("Validation.Failed", Parse(problem).GetProperty("code").GetString());
            Assert.True(Parse(problem).GetProperty("errors").TryGetProperty("credentials", out _), problem);
        }
    }

    [Fact]
    public async Task ABlankCredentialMeansNoTokenOnLinkAndClearOnUpdate()
    {
        const string url = "https://github.com/org/repo.git";
        var (link, linked) = await Send(HttpMethod.Post, "", WithCredentials(url, "   "));
        Assert.Equal(HttpStatusCode.Created, link.StatusCode);
        Assert.False(Parse(linked).GetProperty("hasCredentials").GetBoolean());

        var (_, replaced) = await Send(HttpMethod.Put, "", WithCredentials(url, "fake-token"));
        Assert.True(Parse(replaced).GetProperty("hasCredentials").GetBoolean());
        var (update, blank) = await Send(HttpMethod.Put, "", WithCredentials(url, "   "));
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.False(Parse(blank).GetProperty("hasCredentials").GetBoolean());
    }

    [Theory]
    [InlineData("https://github.com/org/other.git", true)]
    [InlineData("https://GITHUB.COM:443/org/repo.git", true)]
    [InlineData("https://gitlab.com/org/repo.git", false)]
    public async Task AnOmittedCredentialIsKeptOnlyWhileTheAuthorityStays(string newUrl, bool kept)
    {
        await Send(HttpMethod.Post, "", WithCredentials("https://github.com/org/repo.git", "fake-token"));

        var (update, body) = await Send(HttpMethod.Put, "", JsonSerializer.Serialize(new { url = newUrl, defaultBranch = "main" }));

        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        Assert.Equal(kept, Parse(body).GetProperty("hasCredentials").GetBoolean());
        Assert.False(Parse(body).GetProperty("syncStale").GetBoolean());
    }

    private static string WithCredentials(string url, string credentials) =>
        JsonSerializer.Serialize(new { url, defaultBranch = "main", credentials });

    [Fact]
    public async Task AnotherSpellingOfTheProjectIdDoesNotGiveANewSyncQuota()
    {
        await Send(HttpMethod.Post, "", """{"url":"https://github.com/org/repo.git","defaultBranch":"main"}""");
        for (var i = 0; i < 6; i++) await Send(HttpMethod.Post, "/sync");

        foreach (var spelling in new[] { ProjectId.ToString("D").ToUpperInvariant(), ProjectId.ToString("N"), ProjectId.ToString("B") })
        {
            var response = await _h.Client.SendAsync(
                AiProviderHarness.Request(HttpMethod.Post, $"projects/{spelling}/repository/sync", Admin, null));
            Assert.Equal(HttpStatusCode.TooManyRequests, response.StatusCode);
        }
    }

    [Fact]
    public async Task SyncIsLimitedToSixRequestsPerProjectWithRetryAfter()
    {
        await Send(HttpMethod.Post, "", """{"url":"https://github.com/org/repo.git","defaultBranch":"main"}""");
        for (var i = 0; i < 6; i++)
        {
            var (accepted, _) = await Send(HttpMethod.Post, "/sync");
            Assert.Equal(HttpStatusCode.Accepted, accepted.StatusCode);
        }
        var (limited, body) = await Send(HttpMethod.Post, "/sync");
        Assert.Equal(HttpStatusCode.TooManyRequests, limited.StatusCode);
        Assert.Equal("Http.TooManyRequests", Parse(body).GetProperty("code").GetString());
        Assert.True(limited.Headers.Contains("Retry-After"));
    }
}
