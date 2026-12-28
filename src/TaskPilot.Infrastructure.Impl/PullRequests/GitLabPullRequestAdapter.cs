using System.Text.Json;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Infrastructure.Git;

namespace TaskPilot.Infrastructure.PullRequests;

internal sealed class GitLabPullRequestAdapter : PullRequestAdapterBase
{
    public override GitHostVendor Vendor => GitHostVendor.GitLab;
    public override string HostName => "gitlab.com";
    public override Uri ApiBaseAddress => new("https://gitlab.com/api/v4/");

    public override string RepositoryPath(string owner, string name) => $"projects/{E(owner + "/" + name)}/merge_requests";
    public override int PullRequestNumber(JsonElement item) => Integer(item, "iid");

    public override string BuildListUri(string path, PullRequestRequest request, int page)
    {
        var source = E(request.SourceBranch.Value);
        var target = E(request.TargetBranch.Value);
        return $"{path}?state=opened&source_branch={source}&target_branch={target}&per_page={PageSize}&page={page}";
    }

    public override bool TryReadPullRequest(JsonElement item, PullRequestRequest request, out AdapterPullRequest pullRequest)
    {
        pullRequest = default!;
        var sourceBranch = String(item, "source_branch");
        var targetBranch = String(item, "target_branch");
        var sourceProject = Integer(item, "source_project_id");
        var targetProject = Integer(item, "target_project_id");
        var number = Integer(item, "iid");
        if (sourceBranch is null || targetBranch is null || sourceProject <= 0 || targetProject <= 0 || number <= 0)
        {
            return false;
        }

        pullRequest = new AdapterPullRequest(
            number,
            String(item, "description"),
            String(item, "state") == "opened",
            sourceBranch == request.SourceBranch.Value && targetBranch == request.TargetBranch.Value,
            sourceProject != targetProject);
        return true;
    }

    public override string CreatePayload(PullRequestRequest request, string? taskBase) => Json(new
    {
        title = request.Title.Value,
        description = PullRequestBodyBuilder.Body(request, taskBase),
        source_branch = request.SourceBranch.Value,
        target_branch = request.TargetBranch.Value,
    });

    public override string CommentsUri(string path, int number, int page)
    {
        var commentsPath = $"{path}/{number}/notes?per_page={PageSize}";
        return page == 1 ? commentsPath : $"{commentsPath}&page={page}";
    }

    public override string? CommentText(JsonElement item) => String(item, "body");
    public override string CommentPayload(string body) => CommentJson(body);
    public override void SetAuthorization(System.Net.Http.Headers.HttpRequestHeaders headers, string token) =>
        headers.TryAddWithoutValidation("PRIVATE-TOKEN", token);
}
