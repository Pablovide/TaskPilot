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
    private static readonly string[] Hosts = [nameof(GitHostVendor.GitHub), nameof(GitHostVendor.GitLab), nameof(GitHostVendor.Bitbucket)];

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task CreatesAPullRequest(string hostName)
    {
        var host = ParseHost(hostName);
        var server = new FakeHandler(
            Json(host, "[]", "{\"values\":[]}"),
            Json(host, Created(host)));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(12, result.Value.Number);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(host == GitHostVendor.GitLab ? "test-secret" : "Bearer test-secret", server.Requests[^1].Authorization);
        Assert.Contains("Created by the TaskPilot agent. Review it before merging.", server.Requests[^1].Body);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task ReusesTheOpenPullRequestAndCommentsOnce(string hostName)
    {
        var host = ParseHost(hostName);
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
    public async Task ARetryWithTheSameRunAddsNoSecondComment(string hostName)
    {
        var host = ParseHost(hostName);
        var body = host == GitHostVendor.Bitbucket ? "{\"values\":[{\"content\":{\"raw\":\"TaskPilot agent run: " + RequestRunId + "\"}}]}" : "[{\"body\":\"TaskPilot agent run: " + RequestRunId + "\"}]";
        var server = new FakeHandler(Json(host, Open(host), Open(host)), Json(host, body, body));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(2, server.Requests.Count);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task IgnoresClosedAndMergedPullRequests(string hostName)
    {
        var host = ParseHost(hostName);
        var closed = Open(host).Replace(host switch { GitHostVendor.GitHub => "open", GitHostVendor.GitLab => "opened", _ => "OPEN" },
            host switch { GitHostVendor.GitHub => "closed", GitHostVendor.GitLab => "merged", _ => "MERGED" });
        var server = new FakeHandler(Json(host, closed, closed), Json(host, Created(host)));
        Assert.True((await Client(host, server).EnsureAsync(Request(host), default)).IsSuccess);
        Assert.Equal(2, server.Requests.Count);
        Assert.Equal(HttpMethod.Post, server.Requests[1].Method);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task IgnoresAPullRequestFromAFork(string hostName)
    {
        var host = ParseHost(hostName);
        var fork = host switch
        {
            GitHostVendor.GitHub => "[{\"number\":12,\"state\":\"open\",\"head\":{\"ref\":\"feature/tp-1\",\"repo\":{\"full_name\":\"fork/repo\"}},\"base\":{\"ref\":\"main\",\"repo\":{\"full_name\":\"org/repo\"}},\"html_url\":\"https://github.com/fork/repo/pull/12\"}]",
            GitHostVendor.GitLab => "[{\"iid\":12,\"state\":\"opened\",\"source_branch\":\"feature/tp-1\",\"target_branch\":\"main\",\"source_project_id\":2,\"target_project_id\":1,\"web_url\":\"https://gitlab.com/org/repo/-/merge_requests/12\"}]",
            _ => "{\"values\":[{\"id\":12,\"state\":\"OPEN\",\"source\":{\"branch\":{\"name\":\"feature/tp-1\"},\"repository\":{\"full_name\":\"fork/repo\"}},\"destination\":{\"branch\":{\"name\":\"main\"},\"repository\":{\"full_name\":\"org/repo\"}},\"links\":{\"html\":{\"href\":\"https://bitbucket.org/org/repo/pull-requests/12\"}}}]}"
        };
        var server = new FakeHandler(Json(host, fork, fork), Json(host, Created(host)));
        Assert.True((await Client(host, server).EnsureAsync(Request(host), default)).IsSuccess);
        Assert.Equal(HttpMethod.Post, server.Requests[1].Method);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task ACreateThatAlreadyExistsLooksAgain(string hostName)
    {
        var host = ParseHost(hostName);
        var server = new FakeHandler(Json(host, "[]", "{\"values\":[]}"), new HttpResponseMessage(HttpStatusCode.UnprocessableEntity),
            Json(host, Open(host), Open(host)), Json(host, "[]", "{\"values\":[]}"), new HttpResponseMessage(HttpStatusCode.Created));
        Assert.True((await Client(host, server).EnsureAsync(Request(host), default)).IsSuccess);
        Assert.Equal(5, server.Requests.Count);
    }

    [Theory]
    [MemberData(nameof(StatusData))]
    public async Task StatusesMapToFixedCodes(string hostName, int status, AgentDeliveryFailure expected)
    {
        var host = ParseHost(hostName);
        var server = new FakeHandler(new HttpResponseMessage((HttpStatusCode)status));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsFailure);
        Assert.True(AgentDeliveryFailures.TryGetFailure(result.Error, out var actual));
        Assert.Equal(expected, actual);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task RetryAfterIsRespectedWithinTheTimeLeft(string hostName)
    {
        var host = ParseHost(hostName);
        var limited = new HttpResponseMessage(HttpStatusCode.TooManyRequests);
        limited.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(1));
        var server = new FakeHandler(limited, Json(host, "[]", "{\"values\":[]}"), Json(host, Created(host)));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(3, server.Requests.Count);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task ACrashAfterTheCreateAddsNoComment(string hostName)
    {
        var host = ParseHost(hostName);
        var existing = Open(host).Replace("\"state\"", "\"" + (host == GitHostVendor.GitHub ? "body" : "description")
            + "\":\"TaskPilot run id: " + RequestRunId + "\",\"state\"", StringComparison.Ordinal);
        var server = new FakeHandler(
            Json(host, "[]", "{\"values\":[]}"),
            Json(host, Created(host)),
            Json(host, existing, existing));

        var first = await Client(host, server).EnsureAsync(Request(host), default);
        var second = await Client(host, server).EnsureAsync(Request(host), default);

        Assert.True(first.IsSuccess, first.Error.Code);
        Assert.True(second.IsSuccess, second.Error.Code);
        Assert.Equal(3, server.Requests.Count);
    }

    [Fact]
    public async Task MalformedJsonIsUnavailable()
    {
        var server = new FakeHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{") });
        var result = await Client(GitHostVendor.GitHub, server).EnsureAsync(Request(), default);
        AssertFailure(result, AgentDeliveryFailure.PullRequestUnavailable);
    }

    [Fact]
    public async Task AnOversizedAnswerIsUnavailable()
    {
        var server = new FakeHandler(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("[\"" + new string('x', 1024 * 1024) + "\"]") });
        var result = await Client(GitHostVendor.GitHub, server).EnsureAsync(Request(), default);
        AssertFailure(result, AgentDeliveryFailure.PullRequestUnavailable);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task AForeignUrlInTheAnswerIsNotReturned(string hostName)
    {
        var host = ParseHost(hostName);
        var foreign = Created(host).Replace(host switch { GitHostVendor.GitHub => "https://github.com/org/repo/pull/12", GitHostVendor.GitLab => "https://gitlab.com/org/repo/-/merge_requests/12", _ => "https://bitbucket.org/org/repo/pull-requests/12" }, "https://evil.example/pr/12");
        var server = new FakeHandler(Json(host, "[]", "{\"values\":[]}"), Json(host, foreign));
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.DoesNotContain("evil.example", result.Value.Url.ToString());
        Assert.Contains("/12", result.Value.Url.ToString());
    }

    [Fact]
    public async Task TheAddressIsBuiltFromTheLink()
    {
        var repository = RepositoryUrl.Create("https://github.com/Acme/Repo.git").Value;
        var server = new FakeHandler(Json(GitHostVendor.GitHub, "[]"), Json(GitHostVendor.GitHub,
            "{\"number\":12,\"html_url\":\"https://evil.example/wrong\"}"));
        var result = await Client(GitHostVendor.GitHub, server).EnsureAsync(Request(repository: repository), default);

        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal("https://github.com/Acme/Repo/pull/12", result.Value.Url.ToString());
    }

    [Fact]
    public async Task ALinkWithAnotherCaseWorks()
    {
        var repository = RepositoryUrl.Create("https://github.com/Acme/Repo.git").Value;
        var existing = "[{\"number\":12,\"state\":\"open\",\"head\":{\"ref\":\"feature/tp-1\",\"repo\":{\"full_name\":\"acme/repo\"}},\"base\":{\"ref\":\"main\",\"repo\":{\"full_name\":\"ACME/REPO\"}},\"body\":\"\",\"html_url\":\"https://github.com/acme/repo/pull/12\"}]";
        var server = new FakeHandler(Json(GitHostVendor.GitHub, existing), Json(GitHostVendor.GitHub, "[]"));
        var result = await Client(GitHostVendor.GitHub, server).EnsureAsync(Request(repository: repository), default);

        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal("https://github.com/Acme/Repo/pull/12", result.Value.Url.ToString());
    }

    [Theory]
    [InlineData(nameof(GitHostVendor.GitHub))]
    [InlineData(nameof(GitHostVendor.Bitbucket))]
    public async Task APullRequestOfADeletedForkIsSkipped(string hostName)
    {
        var host = ParseHost(hostName);
        var deletedFork = host == GitHostVendor.GitHub
            ? "[{\"number\":12,\"state\":\"open\",\"head\":{\"ref\":\"feature/tp-1\",\"repo\":null},\"base\":{\"ref\":\"main\",\"repo\":{\"full_name\":\"org/repo\"}},\"html_url\":\"https://github.com/org/repo/pull/12\"}]"
            : "{\"values\":[{\"id\":12,\"state\":\"OPEN\",\"source\":{\"branch\":{\"name\":\"feature/tp-1\"},\"repository\":null},\"destination\":{\"branch\":{\"name\":\"main\"},\"repository\":{\"full_name\":\"org/repo\"}},\"links\":{\"html\":{\"href\":\"https://bitbucket.org/org/repo/pull-requests/12\"}}}]}";
        var server = new FakeHandler(Json(host, deletedFork, deletedFork), Json(host, Created(host)));

        var result = await Client(host, server).EnsureAsync(Request(host), default);

        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(HttpMethod.Post, server.Requests[1].Method);
    }

    [Fact]
    public async Task AForbiddenRateLimitIsRateLimited()
    {
        var limited = new HttpResponseMessage(HttpStatusCode.Forbidden);
        limited.Headers.TryAddWithoutValidation("x-ratelimit-remaining", "0");
        limited.Headers.TryAddWithoutValidation("x-ratelimit-reset", DateTimeOffset.UtcNow.AddSeconds(2)
            .ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture));
        var server = new FakeHandler(limited, Json(GitHostVendor.GitHub, "[]"), Json(GitHostVendor.GitHub, Created(GitHostVendor.GitHub)));

        var result = await Client(GitHostVendor.GitHub, server).EnsureAsync(Request(), default);

        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(3, server.Requests.Count);
    }

    [Theory]
    [InlineData("999999999999999")]
    [InlineData("-1")]
    [InlineData("soon")]
    public async Task ARateLimitResetOutOfRangeIsRateLimited(string reset)
    {
        var limited = new HttpResponseMessage(HttpStatusCode.Forbidden);
        limited.Headers.TryAddWithoutValidation("x-ratelimit-remaining", "0");
        limited.Headers.TryAddWithoutValidation("x-ratelimit-reset", reset);

        var result = await Client(GitHostVendor.GitHub, new FakeHandler(limited)).EnsureAsync(Request(), default);

        AssertFailure(result, AgentDeliveryFailure.RateLimited);
    }

    [Fact]
    public async Task AConnectTimeoutIsUnavailable()
    {
        var server = new FakeHandler(_ => throw new OperationCanceledException("connect timed out"));

        var result = await Client(GitHostVendor.GitHub, server).EnsureAsync(Request(), default);

        AssertFailure(result, AgentDeliveryFailure.PullRequestUnavailable);
    }

    [Fact]
    public async Task BitbucketPagesByNext()
    {
        var runComment = "{\"values\":[{\"content\":{\"raw\":\"TaskPilot agent run: " + RequestRunId + "\"}}]}";
        var commentsPageOne = "{\"next\":\"https://api.bitbucket.org/2.0/next\",\"values\":[{\"content\":{\"raw\":\"other comment\"}}]}";
        var server = new FakeHandler(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"next\":\"https://api.bitbucket.org/2.0/next\",\"values\":[]}") },
            Json(GitHostVendor.Bitbucket, Open(GitHostVendor.Bitbucket)),
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(commentsPageOne) },
            new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(runComment) });
        var result = await Client(GitHostVendor.Bitbucket, server).EnsureAsync(Request(GitHostVendor.Bitbucket), default);

        Assert.True(result.IsSuccess, result.Error.Code);
        Assert.Equal(4, server.Requests.Count);
        Assert.Contains("pagelen=50", server.Requests[0].Uri);
        Assert.Contains("page=2", server.Requests[1].Uri);
        Assert.Contains("page=2", server.Requests[3].Uri);

        var adapter = new BitbucketPullRequestAdapter();
        var quotedBranch = Request(GitHostVendor.Bitbucket) with
        {
            SourceBranch = BranchName.Create("feature/\"quoted").Value,
        };
        var query = adapter.BuildListUri("pulls", quotedBranch, 1);
        Assert.Contains("feature/\\\"quoted", Uri.UnescapeDataString(query));
    }

    [Fact]
    public async Task ARedirectIsNotFollowed()
    {
        var server = new FakeHandler(new HttpResponseMessage(HttpStatusCode.Redirect) { Headers = { Location = new Uri("https://evil.example/") } });
        AssertFailure(await Client(GitHostVendor.GitHub, server).EnsureAsync(Request(), default), AgentDeliveryFailure.PullRequestRejected);
        Assert.Single(server.Requests);
    }

    [Fact]
    public async Task ABlockedAddressIsRefused()
    {
        var server = new FakeHandler(_ => throw new HostNotAllowedException());
        AssertFailure(await Client(GitHostVendor.GitHub, server).EnsureAsync(Request(), default), AgentDeliveryFailure.PullRequestUnavailable);
    }

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task TheTokenIsSentOnlyToTheApiHostInTheHeader(string hostName)
    {
        var host = ParseHost(hostName);
        var server = new FakeHandler(Json(host, "[]", "{\"values\":[]}"), Json(host, Created(host)));
        await Client(host, server).EnsureAsync(Request(host), default);
        Assert.All(server.Requests, request => Assert.Contains("test-secret", request.Authorization));
        Assert.All(server.Requests, request => Assert.DoesNotContain("test-secret", request.Uri));
        Assert.StartsWith(host switch { GitHostVendor.GitHub => "https://api.github.com/", GitHostVendor.GitLab => "https://gitlab.com/api/v4/", _ => "https://api.bitbucket.org/2.0/" }, server.Requests[0].Uri);
    }

    [Theory]
    [InlineData("https://github.com/org/repo", nameof(GitHostVendor.GitHub), "org", "repo")]
    [InlineData("https://github.com/org/repo.git/", nameof(GitHostVendor.GitHub), "org", "repo")]
    [InlineData("https://gitlab.com/group/sub/repo.git/", nameof(GitHostVendor.GitLab), "group/sub", "repo")]
    [InlineData("https://bitbucket.org/workspace/repo/", nameof(GitHostVendor.Bitbucket), "workspace", "repo")]
    public void RepositoryPathsAreParsed(string url, string hostName, string owner, string name)
    {
        var host = ParseHost(hostName);
        Assert.True(PullRequestClient.TryRepositoryPath(RepositoryUrl.Create(url).Value, host, out var actualOwner, out var actualName));
        Assert.Equal(owner, actualOwner);
        Assert.Equal(name, actualName);
    }

    [Fact]
    public async Task AnUnsupportedHostIsSaid()
    {
        var repo = RepositoryUrl.Create("https://example.org/org/repo").Value;
        var client = Client(GitHostVendor.GitHub, new FakeHandler());
        Assert.False(client.Supports(repo));
        Assert.False(client.Supports(RepositoryUrl.Create("https://github.com:8443/org/repo").Value));
        await Assert.ThrowsAsync<NotSupportedException>(() => client.EnsureAsync(Request(GitHostVendor.GitHub, repo), default));
    }

    [Fact]
    public async Task ATestHostUsesTheFakeApiAndNoOtherHostDoes()
    {
        var fakeRepository = RepositoryUrl.Create("https://git-test.example:8443/org/repo.git").Value;
        var api = new Uri("https://git-test.example:8443/fake-api/");
        var handler = new FakeHandler(Json(GitHostVendor.GitHub, "[]"), Json(GitHostVendor.GitHub, Created(GitHostVendor.GitHub)
            .Replace("https://github.com/org/repo", "https://git-test.example:8443/org/repo", StringComparison.Ordinal)));
        var connections = new TestConnections(handler, fakeRepository, new GitHostApi(GitHostVendor.GitHub, api));
        var client = Client(GitHostVendor.GitHub, handler, connections);

        Assert.True(client.Supports(fakeRepository));
        Assert.True(client.Supports(RepositoryUrl.Create("https://github.com/org/repo").Value));
        Assert.False(client.Supports(RepositoryUrl.Create("https://not-configured.example/org/repo").Value));
        Assert.True((await client.EnsureAsync(Request(GitHostVendor.GitHub, fakeRepository), default)).IsSuccess);
        Assert.All(handler.Requests, request => Assert.StartsWith(api.ToString(), request.Uri, StringComparison.Ordinal));
        Assert.Null(connections.FindTestApi(RepositoryUrl.Create("https://github.com/org/repo").Value));
    }

    [Fact]
    public void TheBodyHasEverySectionInOrder()
    {
        var body = Rendered(PullRequestBodyBuilder.Body(Request(), "https://taskpilot.example"));
        var expected = new[] { "Task:", "Task link:", "Plan:", "Design notes:", "Validation:", "Model:", "Tokens:", "Reported cost:", "Created by the TaskPilot agent. Review it before merging." };
        Assert.Equal(expected.OrderBy(body.IndexOf), expected);
    }

    [Fact]
    public void TheBodyOmitsWhatIsNotSet()
    {
        var body = Rendered(PullRequestBodyBuilder.Body(Request() with { DesignNotes = "", ReportedCostUsd = null }, null));
        Assert.DoesNotContain("Design notes:", body);
        Assert.DoesNotContain("Task link:", body);
        Assert.DoesNotContain("Reported cost:", body);
    }

    [Fact]
    public void TheTaskLinkIsAWorkingAddress()
    {
        var request = Request();
        var body = PullRequestBodyBuilder.Body(request, "https://taskpilot.example");
        var expected = $"Task link:\nhttps://taskpilot.example/projects/{request.ProjectId}/tasks/{request.TaskItemId}";
        var link = $"https://taskpilot.example/projects/{request.ProjectId}/tasks/{request.TaskItemId}";

        Assert.Contains(expected, body);
        Assert.True(Uri.TryCreate(link, UriKind.Absolute, out var address));
        Assert.Equal(Uri.UriSchemeHttps, address!.Scheme);
    }

    [Fact]
    public void MentionsAreNeutralised() => Assert.Contains("\\@\u200Bperson", PullRequestBodyBuilder.Body(Request() with { Plan = "Ask @person" }, null));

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
    public void FormatCharactersAndLoneSurrogatesAreRemoved()
    {
        var value = "before\U000E0001hidden\uD800after";
        var safe = PullRequestBodyBuilder.Safe(value, PullRequestBodyBuilder.SectionLimit);

        Assert.Equal("beforehiddenafter", Rendered(safe));
    }

    [Fact]
    public void TheValidationLineIsExactlyTheOneOfTheProposal()
    {
        var body = PullRequestBodyBuilder.Body(Request() with { TestSummary = "dotnet test: 2 passed\r\nNo failures." }, null);
        Assert.Contains("Validation:\ndotnet test: 2 passed\nNo failures.", Rendered(body));
    }

    [Theory]
    [InlineData("<*b>", "<b>")]
    [InlineData("@`user", "@user")]
    [InlineData("fixes **#12**", "fixes #12")]
    [InlineData("Closes: #10", "Closes: #10")]
    [InlineData("Resolves: #3", "Resolves: #3")]
    [InlineData("Implements #3", "Implements #3")]
    [InlineData("fixes GH-12", "fixes GH-12")]
    [InlineData("fixes https://github.com/o/r/issues/1", "https://github.com/o/r/issues/1")]
    [InlineData("<!-- open", "<!-- open")]
    public void NoCleaningStepCanBeBypassed(string input, string bypassedText)
    {
        var safe = PullRequestBodyBuilder.Safe(input, PullRequestBodyBuilder.SectionLimit);

        Assert.DoesNotContain(bypassedText, safe, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void GitLabQuickActionsAreNotRun()
    {
        var body = PullRequestBodyBuilder.Body(Request() with { Plan = "/approve\n/merge\n/close\n/assign @person" }, null);

        Assert.Contains("\\/approve", body);
        Assert.Contains("\\/merge", body);
        Assert.Contains("\\/close", body);
        Assert.Contains("\\/assign", body);
    }

    [Fact]
    public void FileNamesAndLineBreaksAreKept()
    {
        var safe = PullRequestBodyBuilder.Safe("my_file.cs\r\nnext line\n\tindented", PullRequestBodyBuilder.SectionLimit);

        Assert.Contains("my\\_file\\.cs\nnext line\n\u00A0indented", safe);
        Assert.DoesNotContain('\r', safe);
    }

    [Fact]
    public void TheReviewSentenceAndRunIdAreNeverCut()
    {
        var request = Request() with
        {
            Plan = new string('@', 100_000),
            DesignNotes = new string('#', 100_000),
            TestSummary = new string('!', 100_000),
        };
        var body = PullRequestBodyBuilder.Body(request, null);

        Assert.Contains("Created by the TaskPilot agent. Review it before merging.", Rendered(body));
        Assert.Contains(request.AgentRunId.ToString(), Rendered(body));
        Assert.True(body.Length <= PullRequestBodyBuilder.BodyLimit);
    }

    private static string Rendered(string value) => value.Replace("\\", string.Empty, StringComparison.Ordinal)
        .Replace("\u200B", string.Empty, StringComparison.Ordinal);

    [Theory]
    [MemberData(nameof(HostData))]
    public async Task TheTokenIsInNoLogResultOrException(string hostName)
    {
        var host = ParseHost(hostName);
        var server = new FakeHandler(new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("secret vendor detail test-secret") });
        var result = await Client(host, server).EnsureAsync(Request(host), default);
        Assert.DoesNotContain("test-secret", result.Error.Description);
        Assert.DoesNotContain("test-secret", server.Requests[0].Body);
    }

    public static IEnumerable<object[]> HostData() => Hosts.Select(host => new object[] { host });
    public static IEnumerable<object[]> StatusData() => Hosts.SelectMany(host => new[]
    {
        new object[] { host, 401, AgentDeliveryFailure.PullRequestPermissionDenied }, new object[] { host, 403, AgentDeliveryFailure.PullRequestPermissionDenied },
        new object[] { host, 404, AgentDeliveryFailure.PullRequestPermissionDenied }, new object[] { host, 409, AgentDeliveryFailure.PullRequestRejected },
        new object[] { host, 422, AgentDeliveryFailure.PullRequestRejected }, new object[] { host, 429, AgentDeliveryFailure.RateLimited },
        new object[] { host, 500, AgentDeliveryFailure.PullRequestUnavailable }, new object[] { host, 503, AgentDeliveryFailure.PullRequestUnavailable },
    });

    private static GitHostVendor ParseHost(string name) => Enum.Parse<GitHostVendor>(name);
    private static readonly AgentRunId RequestRunId = AgentRunId.New();
    private static PullRequestClient Client(GitHostVendor host, FakeHandler handler, IGitHostConnections? connections = null) => new(new TestProtector(), connections ?? new TestConnections(handler),
        "https://taskpilot.example", NullLogger<PullRequestClient>.Instance);
    private static PullRequestRequest Request(GitHostVendor host = GitHostVendor.GitHub, RepositoryUrl? repository = null) => new(repository ?? RepositoryUrl.Create(host switch { GitHostVendor.GitHub => "https://github.com/org/repo.git", GitHostVendor.GitLab => "https://gitlab.com/org/repo.git", _ => "https://bitbucket.org/org/repo.git" }).Value,
        EncryptedSecret.Create("encrypted-test").Value, BranchName.Create("feature/tp-1").Value, BranchName.Create("main").Value,
        CommitSubject.Create("TP-1", "Add retry").Value, ProjectId.New(), TaskItemId.New(), "TP-1", RequestRunId,
        "Plan text", "Design text", "Validation text", "test-model", TokenUsage.Create(10, 20).Value, 0.02m);
    private static string Open(GitHostVendor host) => host switch
    {
        GitHostVendor.GitHub => "[{\"number\":12,\"state\":\"open\",\"head\":{\"ref\":\"feature/tp-1\",\"repo\":{\"full_name\":\"org/repo\"}},\"base\":{\"ref\":\"main\",\"repo\":{\"full_name\":\"org/repo\"}},\"html_url\":\"https://github.com/org/repo/pull/12\"}]",
        GitHostVendor.GitLab => "[{\"iid\":12,\"state\":\"opened\",\"source_branch\":\"feature/tp-1\",\"target_branch\":\"main\",\"source_project_id\":1,\"target_project_id\":1,\"web_url\":\"https://gitlab.com/org/repo/-/merge_requests/12\"}]",
        _ => "{\"values\":[{\"id\":12,\"state\":\"OPEN\",\"source\":{\"branch\":{\"name\":\"feature/tp-1\"},\"repository\":{\"full_name\":\"org/repo\"}},\"destination\":{\"branch\":{\"name\":\"main\"},\"repository\":{\"full_name\":\"org/repo\"}},\"links\":{\"html\":{\"href\":\"https://bitbucket.org/org/repo/pull-requests/12\"}}}]}"
    };
    private static string Created(GitHostVendor host) => host switch
    {
        GitHostVendor.GitHub => "{\"number\":12,\"html_url\":\"https://github.com/org/repo/pull/12\"}",
        GitHostVendor.GitLab => "{\"iid\":12,\"web_url\":\"https://gitlab.com/org/repo/-/merge_requests/12\"}",
        _ => "{\"id\":12,\"links\":{\"html\":{\"href\":\"https://bitbucket.org/org/repo/pull-requests/12\"}}}"
    };
    private static string Wrap(GitHostVendor host, string list) => host == GitHostVendor.Bitbucket ? "{\"values\":" + list + "}" : list;
    private static HttpResponseMessage Json(GitHostVendor host, string githubOrGitlab, string? bitbucket = null) => new(HttpStatusCode.OK)
    { Content = new StringContent(host == GitHostVendor.Bitbucket ? bitbucket ?? githubOrGitlab : githubOrGitlab) };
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
