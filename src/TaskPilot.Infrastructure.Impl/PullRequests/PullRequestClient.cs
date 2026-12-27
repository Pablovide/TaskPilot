using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Infrastructure.PullRequests;

public enum PullRequestHost { GitHub, GitLab, Bitbucket }

internal sealed record PullRequestHostEndpoint(PullRequestHost Host, string HostName, Uri ApiBaseAddress);

/// <summary>Vendor REST adapters. The injected endpoint map and handler factory are the test/E2E seam.</summary>
internal sealed partial class PullRequestClient(
    ISecretProtector protector,
    IGitHostConnections connections,
    string? publicUrl,
    ILogger<PullRequestClient> logger) : IPullRequestClient
{
    internal const int PageSize = 100;
    internal const int PageLimit = 10;
    internal const int ResponseLimit = 1024 * 1024;
    internal const int SectionLimit = 8000;
    internal const int BodyLimit = 30000;
    private static readonly PullRequestHostEndpoint[] Endpoints =
    [
        new(PullRequestHost.GitHub, "github.com", new Uri("https://api.github.com/")),
        new(PullRequestHost.GitLab, "gitlab.com", new Uri("https://gitlab.com/api/v4/")),
        new(PullRequestHost.Bitbucket, "bitbucket.org", new Uri("https://api.bitbucket.org/2.0/")),
    ];
    private readonly string? taskBase = ValidTaskBase(publicUrl);

    public bool Supports(RepositoryUrl repository) => FindHost(repository) is not null || connections.FindTestApi(repository) is not null;

    public async Task<Result<PullRequestReference>> EnsureAsync(PullRequestRequest request, CancellationToken cancellationToken)
    {
        var testApi = connections.FindTestApi(request.Repository);
        var host = testApi is null ? FindHost(request.Repository) : ToHost(testApi.Vendor);
        if (host is null) throw new NotSupportedException("This repository host has no pull request adapter.");
        if (!TryRepositoryPath(request.Repository, host.Value, out var owner, out var name))
            return Fail(AgentDeliveryFailure.PullRequestRejected);
        var clear = protector.Unprotect(request.Credential);
        if (clear.IsFailure) return Fail(AgentDeliveryFailure.PullRequestPermissionDenied);
        var token = clear.Value;
        var started = Stopwatch.StartNew();
        try
        {
            using var client = CreateClient(host.Value, testApi);
            var repositoryPath = host.Value switch
            {
                PullRequestHost.GitHub => $"repos/{E(owner)}/{E(name)}/pulls",
                PullRequestHost.GitLab => $"projects/{E(owner + "/" + name)}/merge_requests",
                _ => $"repositories/{E(owner)}/{E(name)}/pullrequests",
            };
            var existing = await FindAsync(client, host.Value, repositoryPath, request, token, started, cancellationToken);
            if (existing.Failure is { } findFailure) return Fail(findFailure);
            if (existing.Item is { } open)
            {
                var comments = await HasRunCommentAsync(client, host.Value, repositoryPath, open.Number, request.AgentRunId.ToString(), token, started, cancellationToken);
                if (comments.Failure is { } commentFailure) return Fail(commentFailure);
                if (!comments.Found)
                {
                    var added = await AddCommentAsync(client, host.Value, repositoryPath, open.Number,
                        PullRequestBodyBuilder.Comment(request.AgentRunId), token, started, cancellationToken);
                    if (added is { } addFailure) return Fail(addFailure);
                }
                return Reference(open.Number, open.Url, request.Repository, host.Value);
            }

            var created = await CreateAsync(client, host.Value, repositoryPath, request, token, started, cancellationToken);
            if (created.Failure is AgentDeliveryFailure.PullRequestRejected)
            {
                var raced = await FindAsync(client, host.Value, repositoryPath, request, token, started, cancellationToken);
                if (raced.Item is { } raceOpen)
                {
                    var already = await HasRunCommentAsync(client, host.Value, repositoryPath, raceOpen.Number,
                        request.AgentRunId.ToString(), token, started, cancellationToken);
                    if (already.Failure is null && !already.Found)
                    {
                        var add = await AddCommentAsync(client, host.Value, repositoryPath, raceOpen.Number,
                            PullRequestBodyBuilder.Comment(request.AgentRunId), token, started, cancellationToken);
                        if (add is null) return Reference(raceOpen.Number, raceOpen.Url, request.Repository, host.Value);
                    }
                    else if (already.Found) return Reference(raceOpen.Number, raceOpen.Url, request.Repository, host.Value);
                }
            }
            if (created.Failure is { } failure) return Fail(failure);
            return Reference(created.Item!.Number, created.Item.Url, request.Repository, host.Value);
        }
        catch (HostNotAllowedException)
        {
            return Fail(AgentDeliveryFailure.PullRequestUnavailable);
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return Fail(AgentDeliveryFailure.RateLimited);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException or JsonException or InvalidOperationException or FormatException or KeyNotFoundException)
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

    internal static PullRequestHost? FindHost(RepositoryUrl repository) => Endpoints
        .FirstOrDefault(x => string.Equals(x.HostName, repository.Value.IdnHost, StringComparison.OrdinalIgnoreCase))?.Host;

    private static PullRequestHost ToHost(GitHostVendor vendor) => vendor switch
    {
        GitHostVendor.GitHub => PullRequestHost.GitHub,
        GitHostVendor.GitLab => PullRequestHost.GitLab,
        GitHostVendor.Bitbucket => PullRequestHost.Bitbucket,
        _ => throw new ArgumentOutOfRangeException(nameof(vendor)),
    };

    internal static bool TryRepositoryPath(RepositoryUrl repository, PullRequestHost host, out string owner, out string name)
    {
        var segments = repository.Value.AbsolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Select(Uri.UnescapeDataString).ToArray();
        owner = name = string.Empty;
        if (segments.Length < 2) return false;
        if (host == PullRequestHost.GitLab)
        {
            name = segments[^1]; owner = string.Join('/', segments[..^1]);
        }
        else
        {
            if (segments.Length != 2) return false;
            owner = segments[0]; name = segments[1];
        }
        if (name.EndsWith(".git", StringComparison.OrdinalIgnoreCase)) name = name[..^4];
        return owner.Length > 0 && name.Length > 0 && !owner.Contains("..", StringComparison.Ordinal) && !name.Contains("..", StringComparison.Ordinal);
    }

    private HttpClient CreateClient(PullRequestHost host, GitHostApi? testApi)
    {
        var endpoint = Endpoints.Single(x => x.Host == host);
        var client = new HttpClient(connections.CreateHandler(), disposeHandler: true)
        { BaseAddress = testApi?.BaseAddress ?? endpoint.ApiBaseAddress, Timeout = Timeout.InfiniteTimeSpan };
        return client;
    }

    private async Task<(Pr? Item, AgentDeliveryFailure? Failure)> FindAsync(HttpClient client, PullRequestHost host,
        string path, PullRequestRequest request, string token, Stopwatch started, CancellationToken ct)
    {
        for (var page = 1; page <= PageLimit; page++)
        {
            var bitbucketQuery = $"source.branch.name=\"{request.SourceBranch.Value}\" AND destination.branch.name=\"{request.TargetBranch.Value}\"";
            var uri = host switch
            {
                PullRequestHost.GitHub => $"{path}?state=open&head={E(path.Split('/')[1] + ":" + request.SourceBranch.Value)}&base={E(request.TargetBranch.Value)}&per_page={PageSize}&page={page}",
                PullRequestHost.GitLab => $"{path}?state=opened&source_branch={E(request.SourceBranch.Value)}&target_branch={E(request.TargetBranch.Value)}&per_page={PageSize}&page={page}",
                _ => $"{path}?state=OPEN&pagelen={PageSize}&page={page}&q={E(bitbucketQuery)}",
            };
            var response = await SendAsync(client, host, HttpMethod.Get, uri, token, null, started, ct);
            if (response.Failure is { } failure) return (null, failure);
            var root = response.Json;
            var items = host == PullRequestHost.Bitbucket ? root.GetProperty("values") : root;
            foreach (var item in items.EnumerateArray())
            {
                var state = GetString(item, host == PullRequestHost.GitHub ? "state" : host == PullRequestHost.GitLab ? "state" : "state");
                if (host == PullRequestHost.GitHub && state != "open" || host == PullRequestHost.GitLab && state != "opened" || host == PullRequestHost.Bitbucket && state != "OPEN") continue;
                if (!MatchesBranches(item, host, request) || IsFork(item, host)) continue;
                var number = host == PullRequestHost.GitLab ? GetInt(item, "iid") : GetInt(item, host == PullRequestHost.Bitbucket ? "id" : "number");
                var url = host == PullRequestHost.GitLab ? GetString(item, "web_url") : host == PullRequestHost.Bitbucket
                    ? GetString(item.GetProperty("links").GetProperty("html"), "href") : GetString(item, "html_url");
                if (number > 0 && !string.IsNullOrWhiteSpace(url)) return (new Pr(number, url), null);
            }
            if (host == PullRequestHost.Bitbucket && GetString(root, "next") is not null) continue;
            if (host == PullRequestHost.GitHub && items.GetArrayLength() == PageSize || host == PullRequestHost.GitLab && items.GetArrayLength() == PageSize) continue;
            break;
        }
        return (null, null);
    }

    private async Task<(Pr? Item, AgentDeliveryFailure? Failure)> CreateAsync(HttpClient client, PullRequestHost host, string path,
        PullRequestRequest request, string token, Stopwatch started, CancellationToken ct)
    {
        object payload = host switch
        {
            PullRequestHost.GitHub => new { title = request.Title.Value, body = PullRequestBodyBuilder.Body(request, taskBase), head = request.SourceBranch.Value, @base = request.TargetBranch.Value },
            PullRequestHost.GitLab => new { title = request.Title.Value, description = PullRequestBodyBuilder.Body(request, taskBase), source_branch = request.SourceBranch.Value, target_branch = request.TargetBranch.Value },
            _ => new { title = request.Title.Value, description = PullRequestBodyBuilder.Body(request, taskBase), source = new { branch = new { name = request.SourceBranch.Value } }, destination = new { branch = new { name = request.TargetBranch.Value } } },
        };
        var result = await SendAsync(client, host, HttpMethod.Post, path, token, JsonSerializer.Serialize(payload), started, ct);
        if (result.Failure is { } failure) return (null, failure);
        var item = result.Json;
        var number = host == PullRequestHost.GitLab ? GetInt(item, "iid") : GetInt(item, host == PullRequestHost.Bitbucket ? "id" : "number");
        var url = host == PullRequestHost.GitLab ? GetString(item, "web_url") : host == PullRequestHost.Bitbucket
            ? GetString(item.GetProperty("links").GetProperty("html"), "href") : GetString(item, "html_url");
        return number > 0 && url is not null ? (new Pr(number, url), null) : (null, AgentDeliveryFailure.PullRequestUnavailable);
    }

    private async Task<(bool Found, AgentDeliveryFailure? Failure)> HasRunCommentAsync(HttpClient client, PullRequestHost host,
        string path, int number, string runId, string token, Stopwatch started, CancellationToken ct)
    {
        var uri = host switch
        {
            PullRequestHost.GitHub => $"{path[..^"/pulls".Length]}/issues/{number}/comments?per_page={PageSize}",
            PullRequestHost.GitLab => $"{path}/{number}/notes?per_page={PageSize}",
            _ => $"{path}/{number}/comments?pagelen={PageSize}",
        };
        for (var page = 1; page <= PageLimit; page++)
        {
            var paged = page == 1 ? uri : uri + (host == PullRequestHost.GitHub || host == PullRequestHost.GitLab ? $"&page={page}" : $"&page={page}");
            var response = await SendAsync(client, host, HttpMethod.Get, paged, token, null, started, ct);
            if (response.Failure is { } failure) return (false, failure);
            var json = response.Json;
            var list = host == PullRequestHost.Bitbucket ? json.GetProperty("values") : json;
            foreach (var comment in list.EnumerateArray())
            {
                var text = host == PullRequestHost.Bitbucket ? GetString(comment, "content") ?? GetString(comment.GetProperty("content"), "raw") : GetString(comment, host == PullRequestHost.GitHub ? "body" : "body");
                if (text?.Contains(runId, StringComparison.Ordinal) == true) return (true, null);
            }
            if (list.GetArrayLength() < PageSize) break;
        }
        return (false, null);
    }

    private async Task<AgentDeliveryFailure?> AddCommentAsync(HttpClient client, PullRequestHost host, string path, int number,
        string body, string token, Stopwatch started, CancellationToken ct)
    {
        var uri = host switch
        {
            PullRequestHost.GitHub => $"{path[..^"/pulls".Length]}/issues/{number}/comments",
            PullRequestHost.GitLab => $"{path}/{number}/notes",
            _ => $"{path}/{number}/comments",
        };
        var payload = host == PullRequestHost.Bitbucket ? JsonSerializer.Serialize(new { content = new { raw = body } }) : JsonSerializer.Serialize(new { body });
        return (await SendAsync(client, host, HttpMethod.Post, uri, token, payload, started, ct)).Failure;
    }

    private async Task<(JsonElement Json, AgentDeliveryFailure? Failure)> SendAsync(HttpClient client, PullRequestHost host,
        HttpMethod method, string uri, string token, string? body, Stopwatch started, CancellationToken ct)
    {
        using var message = new HttpRequestMessage(method, uri);
        message.Headers.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        message.Headers.UserAgent.ParseAdd("TaskPilot/1.0");
        if (host == PullRequestHost.GitLab) message.Headers.TryAddWithoutValidation("PRIVATE-TOKEN", token);
        else message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        if (body is not null) message.Content = new StringContent(body, Encoding.UTF8, "application/json");
        using var response = await client.SendAsync(message, HttpCompletionOption.ResponseHeadersRead, ct);
        if (!response.IsSuccessStatusCode)
        {
            if (logger.IsEnabled(LogLevel.Debug)) ResponseFailed(logger, (int)response.StatusCode);
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var retry = response.Headers.RetryAfter;
                var delay = retry?.Delta ?? (retry?.Date is { } date ? date - DateTimeOffset.UtcNow : TimeSpan.Zero);
                var remaining = TimeSpan.FromSeconds(60) - started.Elapsed;
                if (delay > TimeSpan.Zero && delay <= remaining) { await Task.Delay(delay, ct); return await SendAsync(client, host, method, uri, token, body, started, ct); }
                return (default, AgentDeliveryFailure.RateLimited);
            }
            return (default, response.StatusCode switch
            {
                HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden => AgentDeliveryFailure.PullRequestPermissionDenied,
                HttpStatusCode.NotFound => AgentDeliveryFailure.RepositoryNotFound,
                HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity => AgentDeliveryFailure.PullRequestRejected,
                _ when (int)response.StatusCode >= 500 => AgentDeliveryFailure.PullRequestUnavailable,
                _ => AgentDeliveryFailure.PullRequestRejected,
            });
        }
        if (response.StatusCode == HttpStatusCode.NoContent || response.Content.Headers.ContentLength == 0) return (default, null);
        await using var stream = await response.Content.ReadAsStreamAsync(ct);
        using var buffer = new MemoryStream();
        var chunk = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(chunk, ct);
            if (read == 0) break;
            if (buffer.Length + read > ResponseLimit) return (default, AgentDeliveryFailure.PullRequestUnavailable);
            buffer.Write(chunk, 0, read);
        }
        try { using var document = JsonDocument.Parse(buffer.ToArray()); return (document.RootElement.Clone(), null); }
        catch (JsonException) { return (default, AgentDeliveryFailure.PullRequestUnavailable); }
    }

    private static bool MatchesBranches(JsonElement item, PullRequestHost host, PullRequestRequest request) => host switch
    {
        PullRequestHost.GitHub => GetString(item.GetProperty("head"), "ref") == request.SourceBranch.Value && GetString(item.GetProperty("base"), "ref") == request.TargetBranch.Value,
        PullRequestHost.GitLab => GetString(item, "source_branch") == request.SourceBranch.Value && GetString(item, "target_branch") == request.TargetBranch.Value,
        _ => GetString(item.GetProperty("source").GetProperty("branch"), "name") == request.SourceBranch.Value && GetString(item.GetProperty("destination").GetProperty("branch"), "name") == request.TargetBranch.Value,
    };
    private static bool IsFork(JsonElement item, PullRequestHost host) => host switch
    {
        PullRequestHost.GitLab => GetInt(item, "source_project_id") != GetInt(item, "target_project_id"),
        PullRequestHost.GitHub => GetString(item.GetProperty("head").GetProperty("repo"), "full_name") != GetString(item.GetProperty("base").GetProperty("repo"), "full_name"),
        PullRequestHost.Bitbucket => GetString(item.GetProperty("source").GetProperty("repository"), "full_name") != GetString(item.GetProperty("destination").GetProperty("repository"), "full_name"),
        _ => true,
    };
    private static string? GetString(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;
    private static int GetInt(JsonElement item, string name) => item.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : 0;
    private static string E(string value) => Uri.EscapeDataString(value);
    private static string? ValidTaskBase(string? value) => Uri.TryCreate(value, UriKind.Absolute, out var uri) && uri.Scheme == "https" && uri.UserInfo.Length == 0 ? uri.ToString().TrimEnd('/') : null;
    private static Result<PullRequestReference> Reference(int number, string url, RepositoryUrl repository, PullRequestHost host)
    {
        var parsed = RepositoryUrl.Create(url);
        if (parsed.IsFailure || !parsed.Value.HasSameAuthority(repository) || !TryRepositoryPath(repository, host, out var owner, out var name)) return Fail(AgentDeliveryFailure.PullRequestUnavailable);
        var parts = parsed.Value.Value.AbsolutePath.Trim('/').Split('/');
        if (host == PullRequestHost.GitHub && (parts.Length < 4 || parts[0] != owner || parts[1] != name || parts[^2] != "pull") ||
            host == PullRequestHost.GitLab && (parts.Length < 5 || string.Join('/', parts[..^3]) != owner + "/" + name || parts[^3] != "-" || parts[^2] != "merge_requests") ||
            host == PullRequestHost.Bitbucket && (parts.Length < 4 || parts[0] != owner || parts[1] != name || parts[^2] != "pull-requests")) return Fail(AgentDeliveryFailure.PullRequestUnavailable);
        var result = PullRequestReference.Create(number, url, repository);
        return result.IsSuccess ? result : Fail(AgentDeliveryFailure.PullRequestUnavailable);
    }
    private static Result<PullRequestReference> Fail(AgentDeliveryFailure failure) => Result.Failure<PullRequestReference>(AgentDeliveryFailures.ToError(failure));
    private sealed record Pr(int Number, string Url);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Pull request request failed ({ExceptionType}).")]
    private static partial void RequestFailed(ILogger logger, string exceptionType);

    [LoggerMessage(Level = LogLevel.Debug, Message = "Pull request host returned HTTP {StatusCode}.")]
    private static partial void ResponseFailed(ILogger logger, int statusCode);
}

internal static partial class PullRequestBodyBuilder
{
    internal static string Body(PullRequestRequest request, string? publicUrl)
    {
        var sections = new List<string> { $"Task: {Safe(request.TaskKey, 200)}" };
        if (publicUrl is not null) sections.Add($"Task link: {publicUrl}/projects/{request.ProjectId}/tasks/{request.TaskItemId}");
        sections.Add("Plan:\n" + Safe(request.Plan, PullRequestClient.SectionLimit));
        if (!string.IsNullOrWhiteSpace(request.DesignNotes)) sections.Add("Design notes:\n" + Safe(request.DesignNotes, PullRequestClient.SectionLimit));
        sections.Add("Validation:\n" + Safe(request.TestSummary, PullRequestClient.SectionLimit, preserveLine: true));
        sections.Add("Model: " + Safe(request.Model ?? "Not reported", 300));
        sections.Add($"Tokens: input {request.Usage.Input}, output {request.Usage.Output}");
        if (request.ReportedCostUsd is { } cost) sections.Add($"Reported cost: ${cost.ToString("0.0000", System.Globalization.CultureInfo.InvariantCulture)} USD");
        sections.Add("Created by the TaskPilot agent. Review it before merging.");
        sections.Add($"TaskPilot run id: {request.AgentRunId}");
        var body = string.Join("\n\n", sections);
        return body.Length <= PullRequestClient.BodyLimit ? body : body[..PullRequestClient.BodyLimit];
    }

    internal static string Comment(TaskPilot.Domain.Common.Ids.AgentRunId runId) => $"TaskPilot agent run: {runId}";
    private static string Safe(string? value, int limit, bool preserveLine = false)
    {
        if (string.IsNullOrEmpty(value)) return string.Empty;
        var clean = new string(value.Where(c => !char.IsControl(c) || c is '\n' or '\t').ToArray());
        clean = HtmlComment().Replace(clean, "[comment removed]");
        clean = RawHtml().Replace(clean, match => WebUtility.HtmlEncode(match.Value));
        clean = Mention().Replace(clean, "@​$1");
        clean = Closing().Replace(clean, match => match.Groups[1].Value + " (not an instruction)" + match.Groups[2].Value);
        clean = IssueUrl().Replace(clean, "[issue link omitted]");
        clean = Regex.Replace(clean, @"!\[([^\]]*)\]\([^)]*\)", "$1 [image omitted]");
        clean = Regex.Replace(clean, @"\[([^\]]*)\]\([^)]*\)", "$1 [link omitted]");
        clean = Regex.Replace(clean, @"(?m)^\s{0,3}(#{1,6}|>|[-+*]\s|\d+\.\s)", "");
        clean = Regex.Replace(clean, @"[`*_~]{1,3}", "");
        if (!preserveLine) clean = Regex.Replace(clean, @"\s*\r?\n\s*", " ");
        if (clean.Length > limit) clean = clean[..limit] + "…";
        return clean;
    }
    [GeneratedRegex(@"<!--.*?-->", RegexOptions.Singleline)] private static partial Regex HtmlComment();
    [GeneratedRegex(@"</?[A-Za-z][^>]*>")] private static partial Regex RawHtml();
    [GeneratedRegex(@"@([A-Za-z0-9_-]+)")] private static partial Regex Mention();
    [GeneratedRegex(@"(?i)\b(fixes|fixed|fix|closes|closed|close|resolves|resolved|resolve)(\s+(?:[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+#\d+|#[0-9]+|[A-Z][A-Z0-9_]*-\d+))")] private static partial Regex Closing();
    [GeneratedRegex(@"https?://[^\s)]+/(?:issues|-/issues)/[^\s)]+", RegexOptions.IgnoreCase)] private static partial Regex IssueUrl();
}
