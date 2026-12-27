using System.Text.Json;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Infrastructure.PullRequests;

internal sealed class GitHubPullRequestAdapter : PullRequestAdapterBase
{
    public override GitHostVendor Vendor => GitHostVendor.GitHub;
    public override string HostName => "github.com";
    public override Uri ApiBaseAddress => new("https://api.github.com/");

    public override string RepositoryPath(string owner, string name) => $"repos/{E(owner)}/{E(name)}/pulls";
    public override int PullRequestNumber(JsonElement item) => Integer(item, "number");

    public override string BuildListUri(string path, PullRequestRequest request, int page)
    {
        var owner = path.Split('/')[1];
        var head = E(owner + ":" + request.SourceBranch.Value);
        var target = E(request.TargetBranch.Value);
        return $"{path}?state=open&head={head}&base={target}&per_page={PageSize}&page={page}";
    }

    public override bool TryReadPullRequest(JsonElement item, PullRequestRequest request, out AdapterPullRequest pullRequest)
    {
        pullRequest = default!;
        if (item.ValueKind != JsonValueKind.Object
            || !item.TryGetProperty("head", out var head)
            || !item.TryGetProperty("base", out var @base)
            || head.ValueKind != JsonValueKind.Object
            || @base.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var sourceBranch = String(head, "ref");
        var targetBranch = String(@base, "ref");
        if (sourceBranch is null || targetBranch is null)
        {
            return false;
        }

        var sourceRepo = head.TryGetProperty("repo", out var source) && source.ValueKind == JsonValueKind.Object
            ? String(source, "full_name")
            : null;
        var targetRepo = @base.TryGetProperty("repo", out var destination) && destination.ValueKind == JsonValueKind.Object
            ? String(destination, "full_name")
            : null;
        var number = Integer(item, "number");
        if (number <= 0)
        {
            return false;
        }

        pullRequest = new AdapterPullRequest(
            number,
            String(item, "body"),
            String(item, "state") == "open",
            sourceBranch == request.SourceBranch.Value && targetBranch == request.TargetBranch.Value,
            sourceRepo is null || targetRepo is null || !sourceRepo.Equals(targetRepo, StringComparison.OrdinalIgnoreCase));
        return true;
    }

    public override string CreatePayload(PullRequestRequest request, string? taskBase) => Json(new
    {
        title = request.Title.Value,
        body = PullRequestBodyBuilder.Body(request, taskBase),
        head = request.SourceBranch.Value,
        @base = request.TargetBranch.Value,
    });

    public override string CommentsUri(string path, int number, int page)
    {
        var commentsPath = $"{path[..^"/pulls".Length]}/issues/{number}/comments?per_page={PageSize}";
        return page == 1 ? commentsPath : $"{commentsPath}&page={page}";
    }

    public override string? CommentText(JsonElement item) => String(item, "body");
    public override string CommentPayload(string body) => CommentJson(body);
    public override void SetAuthorization(System.Net.Http.Headers.HttpRequestHeaders headers, string token) => Bearer(headers, token);
}
