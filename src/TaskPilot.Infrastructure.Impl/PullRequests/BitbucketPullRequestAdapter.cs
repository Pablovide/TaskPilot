using System.Text.Json;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Infrastructure.PullRequests;

internal sealed class BitbucketPullRequestAdapter : PullRequestAdapterBase
{
    public override GitHostVendor Vendor => GitHostVendor.Bitbucket;
    public override string HostName => "bitbucket.org";
    public override Uri ApiBaseAddress => new("https://api.bitbucket.org/2.0/");
    public override int PageSize => 50;

    public override string RepositoryPath(string owner, string name) => $"repositories/{E(owner)}/{E(name)}/pullrequests";
    public override int PullRequestNumber(JsonElement item) => Integer(item, "id");

    public override string BuildListUri(string path, PullRequestRequest request, int page)
    {
        var source = QueryValue(request.SourceBranch.Value);
        var destination = QueryValue(request.TargetBranch.Value);
        var query = $"source.branch.name=\"{source}\" AND destination.branch.name=\"{destination}\"";
        return $"{path}?state=OPEN&pagelen={PageSize}&page={page}&q={E(query)}";
    }

    public override bool HasMore(JsonElement root, JsonElement items) => String(root, "next") is not null;
    public override bool CommentsHaveMore(JsonElement root, JsonElement items) => String(root, "next") is not null;

    public override bool TryReadPullRequest(JsonElement item, PullRequestRequest request, out AdapterPullRequest pullRequest)
    {
        pullRequest = default!;
        if (!TryNested(item, "source", "branch", out var sourceBranchObject)
            || !TryNested(item, "destination", "branch", out var destinationBranchObject))
        {
            return false;
        }

        var sourceBranch = String(sourceBranchObject, "name");
        var targetBranch = String(destinationBranchObject, "name");
        if (sourceBranch is null || targetBranch is null)
        {
            return false;
        }

        var sourceRepo = TryNested(item, "source", "repository", out var sourceRepository)
            ? String(sourceRepository, "full_name")
            : null;
        var targetRepo = TryNested(item, "destination", "repository", out var targetRepository)
            ? String(targetRepository, "full_name")
            : null;
        var number = Integer(item, "id");
        if (number <= 0)
        {
            return false;
        }

        pullRequest = new AdapterPullRequest(
            number,
            String(item, "description"),
            String(item, "state") == "OPEN",
            sourceBranch == request.SourceBranch.Value && targetBranch == request.TargetBranch.Value,
            sourceRepo is null || targetRepo is null || !sourceRepo.Equals(targetRepo, StringComparison.OrdinalIgnoreCase));
        return true;
    }

    public override string CreatePayload(PullRequestRequest request, string? taskBase) => Json(new
    {
        title = request.Title.Value,
        description = PullRequestBodyBuilder.Body(request, taskBase),
        source = new { branch = new { name = request.SourceBranch.Value } },
        destination = new { branch = new { name = request.TargetBranch.Value } },
    });

    public override string CommentsUri(string path, int number, int page) =>
        $"{path}/{number}/comments?pagelen={PageSize}&page={page}";

    public override string? CommentText(JsonElement item)
    {
        if (item.ValueKind != JsonValueKind.Object
            || !item.TryGetProperty("content", out var content))
        {
            return null;
        }

        return content.ValueKind == JsonValueKind.String ? content.GetString() : String(content, "raw");
    }

    public override string CommentPayload(string body) => Json(new { content = new { raw = body } });
    public override void SetAuthorization(System.Net.Http.Headers.HttpRequestHeaders headers, string token) => Bearer(headers, token);

    private static string QueryValue(string value) => value
        .Replace("\\", "\\\\", StringComparison.Ordinal)
        .Replace("\"", "\\\"", StringComparison.Ordinal);

    private static bool TryNested(JsonElement item, string first, string second, out JsonElement value)
    {
        value = default;
        return item.ValueKind == JsonValueKind.Object
            && item.TryGetProperty(first, out var firstValue)
            && firstValue.ValueKind == JsonValueKind.Object
            && firstValue.TryGetProperty(second, out value)
            && value.ValueKind == JsonValueKind.Object;
    }
}
