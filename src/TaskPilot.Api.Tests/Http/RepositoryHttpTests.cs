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

    private static JsonElement Parse(string body) => JsonDocument.Parse(body).RootElement.Clone();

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
        Assert.Equal((int)HttpStatusCode.Conflict, JsonDocument.Parse(branchesBody).RootElement.GetProperty("status").GetInt32());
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
