using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;
using TaskPilot.Infrastructure.PullRequests;

namespace TaskPilot.Api.Tests.Infrastructure.PullRequests;

public sealed class PullRequestClientTests
{
    private static readonly PullRequestHost[] Hosts = [PullRequestHost.GitHub, PullRequestHost.GitLab, PullRequestHost.Bitbucket];

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task CreatesAPullRequest(PullRequestHost host)
    {
        var server = new FakeHandler(
            Json(host, "[]", "{\"values\":[]}"),
            Json(host, Created(host)));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(12, result.Value.Number);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(host == PullRequestHost.GitLab ? "test-secret" : "Bearer test-secret", server.Requests[^1].Authorization);
        Assert.Contains("Created by the TaskPilot agent. Review it before merging.", server.Requests[^1].Body);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task ReusesTheOpenPullRequestAndCommentsOnce(PullRequestHost host)
    {
        var server = new FakeHandler(Json(host, Open(host), Open(host)), Json(host, "[]", "{\"values\":[]}"),
            new HttpResponseMessage(HttpStatusCode.Created));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(3, server.Requests.Count);
        Assert.Equal(HttpMethod.Post, server.Requests[2].Method);
        Assert.Contains(RequestRunId.ToString(), server.Requests[2].Body);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task ARetryWithTheSameRunAddsNoSecondComment(PullRequestHost host)
    {
        var body = host == PullRequestHost.Bitbucket ? "{\"values\":[{\"content\":{\"raw\":\"TaskPilot agent run: " + RequestRunId + "\"}}]}" : "[{\"body\":\"TaskPilot agent run: " + RequestRunId + "\"}]";
        var server = new FakeHandler(Json(host, Open(host), Open(host)), Json(host, body, body));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(2, server.Requests.Count);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task IgnoresClosedAndMergedPullRequests(PullRequestHost host)
    {
        var closed = Open(host).Replace(host switch { PullRequestHost.GitHub => "open", PullRequestHost.GitLab => "opened", _ => "OPEN" },
            host switch { PullRequestHost.GitHub => "closed", PullRequestHost.GitLab => "merged", _ => "MERGED" });
        var server = new FakeHandler(Json(host, closed, closed), Json(host, Created(host)));
        Assert.True((await Client(host, server).EnsureAsync(Request(host), default)).IsSuccess);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(HttpMethod.Post, server.Requests[1].Method);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task IgnoresAPullRequestFromAFork(PullRequestHost host)
    {
        var fork = host switch
        {
            PullRequestHost.GitHub => "[{\"number\":12,\"state\":\"open\",\"head\":{\"ref\":\"feature/tp-1\",\"repo\":{\"full_name\":\"fork/repo\"}},\"base\":{\"ref\":\"main\",\"repo\":{\"full_name\":\"org/repo\"}},\"html_url\":\"https://github.com/fork/repo/pull/12\"}]",
            PullRequestHost.GitLab => "[{\"iid\":12,\"state\":\"opened\",\"source_branch\":\"feature/tp-1\",\"target_branch\":\"main\",\"source_project_id\":2,\"target_project_id\":1,\"web_url\":\"https://gitlab.com/org/repo/-/merge_requests/12\"}]",
            _ => "{\"values\":[{\"id\":12,\"state\":\"OPEN\",\"source\":{\"branch\":{\"name\":\"feature/tp-1\"},\"repository\":{\"full_name\":\"fork/repo\"}},\"destination\":{\"branch\":{\"name\":\"main\"},\"repository\":{\"full_name\":\"org/repo\"}},\"links\":{\"html\":{\"href\":\"https://bitbucket.org/org/repo/pull-requests/12\"}}}]}"
        };
        var server = new FakeHandler(Json(host, fork, fork), Json(host, Created(host)));
        Assert.True((await Client(host, server).EnsureAsync(Request(host), default)).IsSuccess);
        Assert.Equal(HttpMethod.Post, server.Requests[1].Method);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task ACreateThatAlreadyExistsLooksAgain(PullRequestHost host)
    {
        var server = new FakeHandler(Json(host, "[]", "{\"values\":[]}"), new HttpResponseMessage(HttpStatusCode.UnprocessableEntity),
            Json(host, Open(host), Open(host)), Json(host, "[]", "{\"values\":[]}"), new HttpResponseMessage(HttpStatusCode.Created));
        Assert.True((await Client(host, server).EnsureAsync(Request(host), default)).IsSuccess);
        Assert.Equal(5, server.Requests.Count);
    }

    [Theory]
    [MemberData(nameof(StatusData))]
    public async Task StatusesMapToFixedCodes(PullRequestHost host, int status, AgentDeliveryFailure expected)
    {
        var server = new FakeHandler(new HttpResponseMessage((HttpStatusCode)status));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsFailure);
        Assert.True(AgentDeliveryFailures.TryGetFailure(result.Error, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task RetryAfterIsRespectedWithinTheTimeLeft(PullRequestHost host)
    {
        var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
        var server = new FakeHandler(limited, Json(host, "[]", "{\"values\":[]}"), Json(host, Created(host)));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task MalformedJsonIsUnavailable()
    {
        var server = new FakeHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{") });
        var result = await Client(PullRequestHost.GitHub, server).EnsureAsync(Request(), default);
        AssertFailure(result, AgentDeliveryFailure.PullRequestUnavailable);
    }

    [Fact]
    public async Task AnOversizedAnswerIsUnavailable()
    {
        var server = new FakeHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[\"" + new string('x', 1024 * 1024) + "\"]") });
        var result = await Client(PullRequestHost.GitHub, server).EnsureAsync(Request(), default);
        AssertFailure(result, AgentDeliveryFailure.PullRequestUnavailable);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task AForeignUrlInTheAnswerIsNotReturned(PullRequestHost host)
    {
        var foreign = Created(host).Replace(host switch { PullRequestHost.GitHub => "https://github.com/org/repo/pull/12", PullRequestHost.GitLab => "https://gitlab.com/org/repo/-/merge_requests/12", _ => "https://bitbucket.org/org/repo/pull-requests/12" }, "https://evil.example/pr/12");
        var server = new FakeHandler(Json(host, "[]", "{\"values\":[]}"), Json(host, foreign));
        AssertFailure(await Client(host, server).EnsureAsync(Request(host), default), AgentDeliveryFailure.PullRequestUnavailable);
    }

    [Fact]
    public async Task ARedirectIsNotFollowed()
    {
        var server = new FakeHandler(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://evil.example/") } });
        AssertFailure(await Client(PullRequestHost.GitHub, server).EnsureAsync(Request(), default), AgentDeliveryFailure.PullRequestRejected);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task ABlockedAddressIsRefused()
    {
        var server = new FakeHandler(_ => throw new HostNotAllowedException());
        AssertFailure(await Client(PullRequestHost.GitHub, server).EnsureAsync(Request(), default), AgentDeliveryFailure.PullRequestUnavailable);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task TheTokenIsSentOnlyToTheApiHostInTheHeader(PullRequestHost host)
    {
        var server = new FakeHandler(Json(host, "[]", "{\"values\":[]}"), Json(host, Created(host)));
        await Client(host, server).EnsureAsync(Request(host), default);
        Assert.All(server.Requests, request => Assert.Contains("test-secret", request.Authorization));
        Assert.All(server.Requests, request => Assert.DoesNotContain("test-secret", request.Uri));
        Assert.StartsWith(host switch { PullRequestHost.GitHub => "https://api.github.com/", PullRequestHost.GitLab => "https://gitlab.com/api/v4/", _ => "https://api.bitbucket.org/2.0/" }, server.Requests[0].Uri);
    }

    [Theory]
    [InlineData("https://github.com/org/repo", PullRequestHost.GitHub, "org", "repo")]
    [InlineData("https://github.com/org/repo.git/", PullRequestHost.GitHub, "org", "repo")]
    [InlineData("https://gitlab.com/group/sub/repo.git/", PullRequestHost.GitLab, "group/sub", "repo")]
    [InlineData("https://bitbucket.org/workspace/repo/", PullRequestHost.Bitbucket, "workspace", "repo")]
    public void RepositoryPathsAreParsed(string url, PullRequestHost host, string owner, string name)
    {
        Assert.True(PullRequestClient.TryRepositoryPath(RepositoryUrl.Create(url).Value, host, out var actualOwner, out var actualName));
        Assert.Equal(owner, actualOwner);
        Assert.Equal(name, actualName);
    }

    [Fact]
    public async Task AnUnsupportedHostIsSaid()
    {
        var repo = RepositoryUrl.Create("https://example.org/org/repo").Value;
        var client = Client(PullRequestHost.GitHub, new FakeHandler());
        Assert.False(client.Supports(repo));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.EnsureAsync(Request(PullRequestHost.GitHub, repo), default));
    }

    [Fact]
    public async Task ATestHostUsesTheFakeApiAndNoOtherHostDoes()
    {
        var fakeRepository = RepositoryUrl.Create("https://git-test.example:8443/org/repo.git").Value;
        var api = new Uri("https://git-test.example:8443/fake-api/");
        var handler = new FakeHandler(Json(PullRequestHost.GitHub, "[]"), Json(PullRequestHost.GitHub, Created(PullRequestHost.GitHub)
            .Replace("https://github.com/org/repo", "https://git-test.example:8443/org/repo", StringComparison.Ordinal)));
        var connections = new TestConnections(handler, fakeRepository, new GitHostApi(GitHostVendor.GitHub, api));
        var client = Client(PullRequestHost.GitHub, handler, connections);

        Assert.True(client.Supports(fakeRepository));
        Assert.True(client.Supports(RepositoryUrl.Create("https://github.com/org/repo").Value));
        Assert.False(client.Supports(RepositoryUrl.Create("https://not-configured.example/org/repo").Value));
        Assert.True((await client.EnsureAsync(Request(PullRequestHost.GitHub, fakeRepository), default)).IsSuccess);
        Assert.All(handler.Requests, request => Assert.StartsWith(api.ToString(), request.Uri, StringComparison.Ordinal));
        Assert.Null(connections.FindTestApi(RepositoryUrl.Create("https://github.com/org/repo").Value));
    }

    [Fact]
    public void TheBodyHasEverySectionInOrder()
    {
        var body = PullRequestBodyBuilder.Body(Request(), "https://taskpilot.example");
        var expected = new[] { "Task:", "Task link:", "Plan:", "Design notes:", "Validation:", "Model:", "Tokens:", "Reported cost:", "Created by the TaskPilot agent. Review it before merging." };
        Assert.Equal(expected.OrderBy(body.IndexOf), expected);
    }

    [Fact]
    public void TheBodyOmitsWhatIsNotSet()
    {
        var body = PullRequestBodyBuilder.Body(Request() with { DesignNotes = "", ReportedCostUsd = null }, null);
        Assert.DoesNotContain("Design notes:", body);
        Assert.DoesNotContain("Task link:", body);
        Assert.DoesNotContain("Reported cost:", body);
    }

    [Fact]
    public void MentionsAreNeutralised() => Assert.Contains("@\u200Bperson", PullRequestBodyBuilder.Body(Request() with { Plan = "Ask @person" }, null));

    [Fact]
    public void ClosingKeywordsAreNeutralised()
    {
        var body = PullRequestBodyBuilder.Body(Request() with { Plan = "fixes #1, closes org/repo#12, resolves GL-1" }, null);
        Assert.DoesNotContain("fixes #1", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("closes org/repo#12", body, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("resolves GL-1", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void HtmlAndHiddenTextAreEscaped()
    {
        var body = PullRequestBodyBuilder.Body(Request() with { Plan = "<!-- hidden --> <script>x</script> ![x](https://img.example/x) **bold**" }, null);
        Assert.DoesNotContain("<!--", body);
        Assert.DoesNotContain("<script>", body);
        Assert.DoesNotContain("![", body);
        Assert.Contains("bold", body);
    }

    [Fact]
    public void LongSectionsAreCut() => Assert.True(PullRequestBodyBuilder.Body(Request() with { Plan = new string('x', 9000) }, null).Length <= PullRequestClient.BodyLimit);

    [Fact]
    public void ControlCharactersAreRemoved() => Assert.DoesNotContain('\u0001', PullRequestBodyBuilder.Body(Request() with { Plan = "a\u0001b" }, null));

    [Fact]
    public void TheValidationLineIsExactlyTheOneOfTheProposal()
    {
        var body = PullRequestBodyBuilder.Body(Request() with { TestSummary = "dotnet test: 2 passed\nNo failures." }, null);
        Assert.Contains("Validation:\ndotnet test: 2 passed\nNo failures.", body);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task TheTokenIsInNoLogResultOrException(PullRequestHost host)
    {
        var server = new FakeHandler(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("secret vendor detail test-secret") });
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.DoesNotContain("test-secret", result.Error.Description);
        Assert.DoesNotContain("test-secret", server.Requests[0].Body);
    }

    public static IEnumerable<object[]> HostData() => Hosts.Select(host => new object[] { host });
    public static IEnumerable<object[]> StatusData() => Hosts.SelectMany(host => new[]
    {
        new object[] { host, 401, AgentDeliveryFailure.PullRequestPermissionDenied }, new object[] { host, 403, AgentDeliveryFailure.PullRequestPermissionDenied },
        new object[] { host, 404, AgentDeliveryFailure.RepositoryNotFound }, new object[] { host, 409, AgentDeliveryFailure.PullRequestRejected },
        new object[] { host, 422, AgentDeliveryFailure.PullRequestRejected }, new object[] { host, 429, AgentDeliveryFailure.RateLimited },
        new object[] { host, 500, AgentDeliveryFailure.PullRequestUnavailable }, new object[] { host, 503, AgentDeliveryFailure.PullRequestUnavailable },
    });

    private static readonly AgentRunId RequestRunId = AgentRunId.New();
    private static PullRequestClient Client(PullRequestHost host, FakeHandler handler, IGitHostConnections? connections = null) => new(new TestProtector(), connections ?? new TestConnections(handler),
        "https://taskpilot.example", NullLogger<PullRequestClient>.Instance);
    private static PullRequestRequest Request(PullRequestHost host = PullRequestHost.GitHub, RepositoryUrl? repository = null) => new(repository ?? RepositoryUrl.Create(host switch { PullRequestHost.GitHub => "https://github.com/org/repo.git", PullRequestHost.GitLab => "https://gitlab.com/org/repo.git", _ => "https://bitbucket.org/org/repo.git" }).Value,
        EncryptedSecret.Create("encrypted-test").Value, BranchName.Create("feature/tp-1").Value, BranchName.Create("main").Value,
        CommitSubject.Create("TP-1", "Add retry").Value, ProjectId.New(), TaskItemId.New(), "TP-1", RequestRunId,
        "Plan text", "Design text", "Validation text", "test-model", TokenUsage.Create(10, 20).Value, 0.02m);
    private static string Open(PullRequestHost host) => host switch
    {
        PullRequestHost.GitHub => "[{\"number\":12,\"state\":\"open\",\"head\":{\"ref\":\"feature/tp-1\",\"repo\":{\"full_name\":\"org/repo\"}},\"base\":{\"ref\":\"main\",\"repo\":{\"full_name\":\"org/repo\"}},\"html_url\":\"https://github.com/org/repo/pull/12\"}]",
        PullRequestHost.GitLab => "[{\"iid\":12,\"state\":\"opened\",\"source_branch\":\"feature/tp-1\",\"target_branch\":\"main\",\"source_project_id\":1,\"target_project_id\":1,\"web_url\":\"https://gitlab.com/org/repo/-/merge_requests/12\"}]",
        _ => "{\"values\":[{\"id\":12,\"state\":\"OPEN\",\"source\":{\"branch\":{\"name\":\"feature/tp-1\"},\"repository\":{\"full_name\":\"org/repo\"}},\"destination\":{\"branch\":{\"name\":\"main\"},\"repository\":{\"full_name\":\"org/repo\"}},\"links\":{\"html\":{\"href\":\"https://bitbucket.org/org/repo/pull-requests/12\"}}}]}"
    };
    private static string Created(PullRequestHost host) => host switch
    {
        PullRequestHost.GitHub => "{\"number\":12,\"html_url\":\"https://github.com/org/repo/pull/12\"}",
        PullRequestHost.GitLab => "{\"iid\":12,\"web_url\":\"https://gitlab.com/org/repo/-/merge_requests/12\"}",
        _ => "{\"id\":12,\"links\":{\"html\":{\"href\":\"https://bitbucket.org/org/repo/pull-requests/12\"}}}"
    };
    private static string Wrap(PullRequestHost host, string list) => host == PullRequestHost.Bitbucket ? "{\"values\":" + list + "}" : list;
    private static HttpResponseMessage Json(PullRequestHost host, string githubOrGitlab, string? bitbucket = null) => new(HttpStatusCode.OK)
    { Content = new StringContent(host == PullRequestHost.Bitbucket ? bitbucket ?? githubOrGitlab : githubOrGitlab) };
    private static void AssertFailure(Result<PullRequestReference> result, AgentDeliveryFailure expected)
    {
        Assert.True(result.IsFailure);
        Assert.True(AgentDeliveryFailures.TryGetFailure(result.Error, out var actual));
        Assert.Equal(expected, actual);
    }

    private sealed class TestProtector : ISecretProtector
    {
        public Result<EncryptedSecret> Protect(string plaintext) => EncryptedSecret.Create("encrypted-test");
        public Result<string> Unprotect(EncryptedSecret secret) => Result.Success("test-secret");
    }

    private sealed class TestConnections(HttpMessageHandler handler, RepositoryUrl? testRepository = null, GitHostApi? testApi = null) : IGitHostConnections
    {
        public HttpMessageHandler CreateHandler() => handler;
        public GitHostApi? FindTestApi(RepositoryUrl repository) => testRepository is not null &&
            repository.Value == testRepository.Value ? testApi : null;
    }

    private sealed class FakeHandler : HttpMessageHandler
    {
        private readonly Queue<Func<HttpRequestMessage, HttpResponseMessage>> responses;
        public List<RequestInfo> Requests { get; } = [];
        public FakeHandler() : this(Array.Empty<HttpResponseMessage>()) { }
        public FakeHandler(params HttpResponseMessage[] responses) : this(responses.Select(response => new Func<HttpRequestMessage, HttpResponseMessage>(_ => response)).ToArray()) { }
        public FakeHandler(params Func<HttpRequestMessage, HttpResponseMessage>[] responses) => this.responses = new Queue<Func<HttpRequestMessage, HttpResponseMessage>>(responses);
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var body = request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken);
            Requests.Add(new RequestInfo(request.Method, request.RequestUri!.ToString(), request.Headers.Authorization?.ToString() ?? request.Headers.GetValues("PRIVATE-TOKEN").SingleOrDefault() ?? "", body));
            return responses.Count == 0 ? new HttpResponseMessage(HttpStatusCode.NoContent) : responses.Dequeue()(request);
        }
    }

    private sealed record RequestInfo(HttpMethod Method, string Uri, string Authorization, string Body);
}
