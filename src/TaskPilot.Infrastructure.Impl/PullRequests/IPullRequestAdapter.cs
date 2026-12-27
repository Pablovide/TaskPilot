using System.Net.Http.Headers;
using System.Text.Json;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Projects.Projects;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Infrastructure.PullRequests;

internal sealed record AdapterPullRequest(
    int Number,
    string? Body,
    bool IsOpen,
    bool MatchesBranches,
    bool IsFork);

internal interface IPullRequestAdapter
{
    GitHostVendor Vendor { get; }
    string HostName { get; }
    Uri ApiBaseAddress { get; }
    int PageSize { get; }
    string RepositoryPath(string owner, string name);
    string BuildListUri(string path, PullRequestRequest request, int page);
    JsonElement Items(JsonElement root);
    bool HasMore(JsonElement root, JsonElement items);
    bool TryReadPullRequest(JsonElement item, PullRequestRequest request, out AdapterPullRequest pullRequest);
    int PullRequestNumber(JsonElement item);
    string CreatePayload(PullRequestRequest request, string? taskBase);
    string CommentsUri(string path, int number, int page);
    string? CommentText(JsonElement item);
    bool CommentsHaveMore(JsonElement root, JsonElement items);
    string CommentPayload(string body);
    void SetAuthorization(HttpRequestHeaders headers, string token);
}

internal abstract class PullRequestAdapterBase : IPullRequestAdapter
{
    public abstract GitHostVendor Vendor { get; }
    public abstract string HostName { get; }
    public abstract Uri ApiBaseAddress { get; }
    public virtual int PageSize => 100;
    public abstract string RepositoryPath(string owner, string name);
    public abstract int PullRequestNumber(JsonElement item);
    public abstract string BuildListUri(string path, PullRequestRequest request, int page);
    public abstract bool TryReadPullRequest(JsonElement item, PullRequestRequest request, out AdapterPullRequest pullRequest);
    public abstract string CreatePayload(PullRequestRequest request, string? taskBase);
    public abstract string CommentsUri(string path, int number, int page);
    public abstract string? CommentText(JsonElement item);
    public abstract string CommentPayload(string body);
    public abstract void SetAuthorization(HttpRequestHeaders headers, string token);

    public virtual JsonElement Items(JsonElement root)
    {
        if (root.ValueKind == JsonValueKind.Array)
        {
            return root;
        }

        if (root.ValueKind == JsonValueKind.Object
            && root.TryGetProperty("values", out var values)
            && values.ValueKind == JsonValueKind.Array)
        {
            return values;
        }

        throw new JsonException("The pull request response does not contain a list.");
    }

    public virtual bool HasMore(JsonElement root, JsonElement items) => items.GetArrayLength() == PageSize;

    public virtual bool CommentsHaveMore(JsonElement root, JsonElement items) => HasMore(root, items);

    protected static string E(string value) => Uri.EscapeDataString(value);

    protected static string? String(JsonElement item, string name)
    {
        if (item.ValueKind == JsonValueKind.Object
            && item.TryGetProperty(name, out var value)
            && value.ValueKind == JsonValueKind.String)
        {
            return value.GetString();
        }

        return null;
    }

    protected static int Integer(JsonElement item, string name)
    {
        if (item.ValueKind == JsonValueKind.Object
            && item.TryGetProperty(name, out var value)
            && value.TryGetInt32(out var number))
        {
            return number;
        }

        return 0;
    }

    protected static string Json(object value) => System.Text.Json.JsonSerializer.Serialize(value);
    protected static string CommentJson(string body) => Json(new { body });
    protected static void Bearer(HttpRequestHeaders headers, string token)
    {
        headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
    }
}
