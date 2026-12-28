using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Infrastructure.PullRequests;

internal sealed partial class PullRequestClient(
    ISecretProtector protector,
    IGitHostConnections connections,
    string? publicUrl,
    ILogger<PullRequestClient> logger) : IPullRequestClient
{
    internal const int PageLimit = 10;
    internal const int ResponseLimit = 1024 * 1024;
    internal const int BodyLimit = PullRequestBodyBuilder.BodyLimit;
    private static readonly IPullRequestAdapter[] Adapters =
    [
        new GitHubPullRequestAdapter(),
        new GitLabPullRequestAdapter(),
        new BitbucketPullRequestAdapter(),
    ];
    private readonly string? taskBase = ValidTaskBase(publicUrl);

    public bool Supports(RepositoryUrl repository) =>
        ResolveAdapter(repository, connections.FindTestApi(repository)) is not null;

    public async Task<Result<PullRequestReference>> EnsureAsync(PullRequestRequest request, CancellationToken cancellationToken)
    {
        var testApi = connections.FindTestApi(request.Repository);
        var adapter = ResolveAdapter(request.Repository, testApi);
        if (adapter is null)
        {
            throw new NotSupportedException("This repository host has no pull request adapter.");
        }

        if (!TryRepositoryPath(request.Repository, adapter.Vendor, out var owner, out var name))
        {
            return Fail(AgentDeliveryFailure.PullRequestRejected);
        }

        var clear = protector.Unprotect(request.Credential);
        if (clear.IsFailure)
        {
            return Fail(AgentDeliveryFailure.PullRequestPermissionDenied);
        }

        var token = clear.Value;
        var started = Stopwatch.StartNew();
        try
        {
            using var client = CreateClient(adapter, testApi);
            var repositoryPath = adapter.RepositoryPath(owner, name);
            var existing = await FindAsync(client, adapter, repositoryPath, request, token, started, cancellationToken);
            if (existing.Failure is { } findFailure)
            {
                return Fail(findFailure);
            }

            if (existing.Item is { } open)
            {
                var comments = await HasRunCommentAsync(client, adapter, repositoryPath, open.Number,
                    open.Body, request.AgentRunId.ToString(), token, started, cancellationToken);
                if (comments.Failure is { } commentFailure)
                {
                    return Fail(commentFailure);
                }

                if (!comments.Found)
                {
                    var added = await AddCommentAsync(client, adapter, repositoryPath, open.Number,
                        PullRequestBodyBuilder.Comment(request.AgentRunId), token, started, cancellationToken);
                    if (added is { } addFailure)
                    {
                        return Fail(addFailure);
                    }
                }

                return Reference(open.Number, request.Repository, adapter);
            }

            var created = await CreateAsync(client, adapter, repositoryPath, request, token, started, cancellationToken);
            if (created.Failure == AgentDeliveryFailure.PullRequestRejected)
            {
                var raced = await FindAsync(client, adapter, repositoryPath, request, token, started, cancellationToken);
                if (raced.Item is { } raceOpen)
                {
                    var already = await HasRunCommentAsync(client, adapter, repositoryPath, raceOpen.Number,
                        raceOpen.Body, request.AgentRunId.ToString(), token, started, cancellationToken);
                    if (already.Failure is null && !already.Found)
                    {
                        var add = await AddCommentAsync(client, adapter, repositoryPath, raceOpen.Number,
                            PullRequestBodyBuilder.Comment(request.AgentRunId), token, started, cancellationToken);
                        if (add is null)
                        {
                            return Reference(raceOpen.Number, request.Repository, adapter);
                        }
                    }
                    else if (already.Found)
                    {
                        return Reference(raceOpen.Number, request.Repository, adapter);
                    }
                }
            }

            if (created.Failure is { } failure)
            {
                return Fail(failure);
            }

            return Reference(created.Item!.Number, request.Repository, adapter);
        }
        catch (HostNotAllowedException)
        {
            return Fail(AgentDeliveryFailure.PullRequestUnavailable);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(AgentDeliveryFailure.PullRequestUnavailable);
        }
        catch (Exception exception) when (IsHandled(exception))
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                var exceptionType = exception.GetType().Name;
                RequestFailed(logger, exceptionType);
            }

            return Fail(AgentDeliveryFailure.PullRequestUnavailable);
        }
        finally
        {
            token = string.Empty;
        }
    }

    internal static bool TryRepositoryPath(RepositoryUrl repository, GitHostVendor vendor, out string owner, out string name)
    {
        var segments = repository.Value.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.UnescapeDataString).ToArray();
        owner = string.Empty;
        name = string.Empty;
        if (segments.Length < 2)
        {
            return false;
        }

        if (vendor == GitHostVendor.GitLab)
        {
            name = segments[^1];
            owner = string.Join('/', segments[..^1]);
        }
        else
        {
            if (segments.Length != 2)
            {
                return false;
            }

            owner = segments[0];
            name = segments[1];
        }

        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        return owner.Length > 0
            && name.Length > 0
            && !owner.Contains("..", StringComparison.Ordinal)
            && !name.Contains("..", StringComparison.Ordinal);
    }

    private static IPullRequestAdapter? ResolveAdapter(RepositoryUrl repository, GitHostApi? testApi = null)
    {
        if (testApi is not null)
        {
            return Adapters.Single(adapter => adapter.Vendor == testApi.Vendor);
        }

        // Another port is another service, and the token of the link belongs only to that one.
        return Adapters.FirstOrDefault(adapter => repository.Value.IsDefaultPort
            && string.Equals(adapter.HostName, repository.Value.IdnHost, StringComparison.OrdinalIgnoreCase));
    }

    private HttpClient CreateClient(IPullRequestAdapter adapter, GitHostApi? testApi) => new(
        connections.CreateHandler(), disposeHandler: true)
    {
        BaseAddress = testApi?.BaseAddress ?? adapter.ApiBaseAddress,
        Timeout = Timeout.InfiniteTimeSpan,
    };

    private async Task<(AdapterPullRequest? Item, AgentDeliveryFailure? Failure)> FindAsync(
        HttpClient client,
        IPullRequestAdapter adapter,
        string path,
        PullRequestRequest request,
        string token,
        Stopwatch started,
        CancellationToken cancellationToken)
    {
        for (var page = 1; page <= PageLimit; page++)
        {
            var response = await SendAsync(client, adapter, HttpMethod.Get,
                adapter.BuildListUri(path, request, page), token, null, started, cancellationToken);
            if (response.Failure is { } failure)
            {
                return (null, failure);
            }

            var root = response.Json;
            var items = adapter.Items(root);
            foreach (var item in items.EnumerateArray())
            {
                try
                {
                    if (adapter.TryReadPullRequest(item, request, out var found)
                        && found.IsOpen
                        && found.MatchesBranches
                        && !found.IsFork
                        && found.Number > 0)
                    {
                        return (found, null);
                    }
                }
                catch (Exception exception) when (exception is InvalidOperationException or KeyNotFoundException or FormatException)
                {
                    continue;
                }
            }

            if (!adapter.HasMore(root, items))
            {
                break;
            }
        }

        return (null, null);
    }

    private async Task<(AdapterPullRequest? Item, AgentDeliveryFailure? Failure)> CreateAsync(
        HttpClient client,
        IPullRequestAdapter adapter,
        string path,
        PullRequestRequest request,
        string token,
        Stopwatch started,
        CancellationToken cancellationToken)
    {
        var result = await SendAsync(client, adapter, HttpMethod.Post, path, token,
            adapter.CreatePayload(request, taskBase), started, cancellationToken);
        if (result.Failure is { } failure)
        {
            return (null, failure);
        }

        var number = adapter.PullRequestNumber(result.Json);
        if (number > 0)
        {
            return (new AdapterPullRequest(number, null, true, true, false), null);
        }

        return (null, AgentDeliveryFailure.PullRequestUnavailable);
    }

    private async Task<(bool Found, AgentDeliveryFailure? Failure)> HasRunCommentAsync(
        HttpClient client,
        IPullRequestAdapter adapter,
        string path,
        int number,
        string? pullRequestBody,
        string runId,
        string token,
        Stopwatch started,
        CancellationToken cancellationToken)
    {
        if (pullRequestBody?.Contains(runId, StringComparison.Ordinal) == true)
        {
            return (true, null);
        }

        for (var page = 1; page <= PageLimit; page++)
        {
            var response = await SendAsync(client, adapter, HttpMethod.Get,
                adapter.CommentsUri(path, number, page), token, null, started, cancellationToken);
            if (response.Failure is { } failure)
            {
                return (false, failure);
            }

            var root = response.Json;
            var items = adapter.Items(root);
            foreach (var item in items.EnumerateArray())
            {
                if (adapter.CommentText(item)?.Contains(runId, StringComparison.Ordinal) == true)
                {
                    return (true, null);
                }
            }

            if (!adapter.CommentsHaveMore(root, items))
            {
                break;
            }
        }

        return (false, null);
    }

    private async Task<AgentDeliveryFailure?> AddCommentAsync(
        HttpClient client,
        IPullRequestAdapter adapter,
        string path,
        int number,
        string body,
        string token,
        Stopwatch started,
        CancellationToken cancellationToken)
    {
        return (await SendAsync(client, adapter, HttpMethod.Post, adapter.CommentsUri(path, number, 1), token,
            adapter.CommentPayload(body), started, cancellationToken)).Failure;
    }

    private async Task<(JsonElement Json, AgentDeliveryFailure? Failure)> SendAsync(
        HttpClient client,
        IPullRequestAdapter adapter,
        HttpMethod method,
        string uri,
        string token,
        string? body,
        Stopwatch started,
        CancellationToken cancellationToken)
    {
        using var message = new HttpRequestMessage(method, uri);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        message.Headers.UserAgent.ParseAdd("TaskPilot/1.0");
        adapter.SetAuthorization(message.Headers, token);
        if (body is not null)
        {
            message.Content = new StringContent(body, Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        if (!response.IsSuccessStatusCode)
        {
            if (logger.IsEnabled(LogLevel.Debug))
            {
                ResponseFailed(logger, (int)response.StatusCode);
            }

            if (response.StatusCode == HttpStatusCode.TooManyRequests
                || IsGitHubRateLimit(response, adapter))
            {
                var delay = RetryDelay(response, adapter);
                var remaining = TimeSpan.FromSeconds(60) - started.Elapsed;
                if (delay > TimeSpan.Zero && delay <= remaining)
                {
                    await Task.Delay(delay, cancellationToken);
                    return await SendAsync(client, adapter, method, uri, token, body, started, cancellationToken);
                }

                return (default, AgentDeliveryFailure.RateLimited);
            }

            return (default, response.StatusCode switch
            {
                // The push has just worked, so the repository exists: a host answers 404 when the token may not see its pull requests.
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden or HttpStatusCode.NotFound
                    => AgentDeliveryFailure.PullRequestPermissionDenied,
                HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity => AgentDeliveryFailure.PullRequestRejected,
                _ when (int)response.StatusCode >= 500 => AgentDeliveryFailure.PullRequestUnavailable,
                _ => AgentDeliveryFailure.PullRequestRejected,
            });
        }

        if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0)
        {
            return (default, null);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, cancellationToken);
            if (read == 0)
            {
                break;
            }

            if (buffer.Length + read > ResponseLimit)
            {
                return (default, AgentDeliveryFailure.PullRequestUnavailable);
            }

            buffer.Write(chunk, 0, read);
        }

        try
        {
            using var document = JsonDocument.Parse(buffer.ToArray());
            return (document.RootElement.Clone(), null);
        }
        catch (JsonException)
        {
            return (default, AgentDeliveryFailure.PullRequestUnavailable);
        }
    }

    private static bool IsGitHubRateLimit(HttpResponseMessage response, IPullRequestAdapter adapter)
    {
        if (adapter.Vendor != GitHostVendor.GitHub || response.StatusCode != HttpStatusCode.Forbidden)
        {
            return false;
        }

        return response.Headers.RetryAfter is not null
            || response.Headers.TryGetValues("x-ratelimit-remaining", out var remaining)
                && remaining.SingleOrDefault() == "0";
    }

    private static bool IsHandled(Exception exception) =>
        exception is HttpRequestException
            or IOException
            or JsonException
            or InvalidOperationException
            or FormatException
            or KeyNotFoundException;

    private static TimeSpan RetryDelay(HttpResponseMessage response, IPullRequestAdapter adapter)
    {
        var retry = response.Headers.RetryAfter;
        if (retry?.Delta is { } delta)
        {
            return delta;
        }

        if (retry?.Date is { } date)
        {
            return date - DateTimeOffset.UtcNow;
        }

        if (adapter.Vendor == GitHostVendor.GitHub
            && response.Headers.TryGetValues("x-ratelimit-remaining", out var remaining)
            && remaining.SingleOrDefault() == "0"
            && response.Headers.TryGetValues("x-ratelimit-reset", out var reset)
            && long.TryParse(reset.SingleOrDefault(), out var epoch)
            && epoch >= 0
            && epoch <= DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return DateTimeOffset.FromUnixTimeSeconds(epoch) - DateTimeOffset.UtcNow;
        }

        return TimeSpan.Zero;
    }

    private static Result<PullRequestReference> Reference(int number, RepositoryUrl repository, IPullRequestAdapter adapter)
    {
        if (!TryRepositoryPath(repository, adapter.Vendor, out var owner, out var name))
        {
            return Fail(AgentDeliveryFailure.PullRequestUnavailable);
        }

        var ownerPath = string.Join('/', owner.Split('/').Select(Uri.EscapeDataString));
        var repositoryPath = $"{repository.Value.GetLeftPart(UriPartial.Authority)}/{ownerPath}/{Uri.EscapeDataString(name)}";
        var suffix = adapter.Vendor switch
        {
            GitHostVendor.GitHub => $"/pull/{number}",
            GitHostVendor.GitLab => $"/-/merge_requests/{number}",
            GitHostVendor.Bitbucket => $"/pull-requests/{number}",
            _ => throw new ArgumentOutOfRangeException(nameof(adapter)),
        };
        var result = PullRequestReference.Create(number, repositoryPath + suffix, repository);
        return result.IsSuccess ? result : Fail(AgentDeliveryFailure.PullRequestUnavailable);
    }

    private static string? ValidTaskBase(string? value)
    {
        if (Uri.TryCreate(value, UriKind.Absolute, out var uri)
            && uri.Scheme == Uri.UriSchemeHttps
            && uri.UserInfo.Length == 0)
        {
            return uri.ToString().TrimEnd('/');
        }

        return null;
    }

    private static Result<PullRequestReference> Fail(AgentDeliveryFailure failure) =>
        Result.Failure<PullRequestReference>(AgentDeliveryFailures.ToError(failure));

    [LoggerMessage(Level = LogLevel.Debug, Message = "Pull request request failed ({ExceptionType}).")]
    private static partial void RequestFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Pull request host returned HTTP {StatusCode}.")]
    private static partial void ResponseFailed(ILogger logger, int statusCode);
}
