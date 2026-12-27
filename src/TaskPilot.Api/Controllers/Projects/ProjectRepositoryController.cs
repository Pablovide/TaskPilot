using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;
using TaskPilot.Api.Http;
using TaskPilot.Api.Auth;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Projects.Repositories;
using TaskPilot.Domain.Projects.Projects;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class ProjectRepositoryController(ProjectRepositoryService repositories, ICurrentUser currentUser, TimeProvider clock) : ApiControllerBase
{
    /// <summary>Get the repository link of a project.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/repository", Name = "GetProjectRepository")]
    [ProducesResponseType<RepositoryLinkDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetProjectRepository(Guid projectId, CancellationToken cancellationToken = default) =>
        (await repositories.GetAsync(new ProjectId(projectId), clock.GetUtcNow(), cancellationToken))
            .ToActionResult(HttpContext, value => Ok(value.ToDto()));

    /// <summary>Link a repository to a project. Response header: Location.</summary>
    /// <remarks>moscow: must; command: Project.LinkRepository; authz: ProjectAccess</remarks>
    [HttpPost("projects/{projectId:guid}/repository", Name = "LinkProjectRepository")]
    [ProducesResponseType<RepositoryLinkDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> LinkProjectRepository(Guid projectId, [FromBody] RepositoryLinkRequest request, CancellationToken cancellationToken = default)
    {
        var credential = CredentialText(request.Credentials);
        var result = await repositories.LinkAsync(new ProjectId(projectId), request.Url, request.DefaultBranch, credential,
            currentUser.Role, [], clock.GetUtcNow(), request.AllowAgentPush ?? false, cancellationToken);
        return result.ToActionResult(HttpContext, value => CreatedAtRoute("GetProjectRepository", new { projectId }, value.ToDto()), ErrorField(result.Error));
    }

    /// <summary>Replace the repository link of a project.</summary>
    /// <remarks>moscow: should; command: Project.UpdateRepositoryLink; authz: ProjectAccess</remarks>
    [HttpPut("projects/{projectId:guid}/repository", Name = "UpdateProjectRepository")]
    [ProducesResponseType<RepositoryLinkDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> UpdateProjectRepository(Guid projectId, [FromBody] RepositoryLinkRequest request, CancellationToken cancellationToken = default)
    {
        var credential = CredentialUpdate(request.Credentials);
        var result = await repositories.UpdateAsync(new ProjectId(projectId), request.Url, request.DefaultBranch, credential,
            currentUser.Role, [], clock.GetUtcNow(), request.AllowAgentPush, cancellationToken);
        return result.ToActionResult(HttpContext, value => Ok(value.ToDto()), ErrorField(result.Error));
    }

    /// <summary>Unlink the repository of a project.</summary>
    /// <remarks>moscow: should; command: Project.UnlinkRepository; authz: ProjectAccess</remarks>
    [HttpDelete("projects/{projectId:guid}/repository", Name = "UnlinkProjectRepository")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> UnlinkProjectRepository(Guid projectId, CancellationToken cancellationToken = default) =>
        (await repositories.UnlinkAsync(new ProjectId(projectId), currentUser.Role, [], cancellationToken)).ToActionResult(HttpContext, NoContent);

    /// <summary>Request a sync of the linked repository. Response header: Location.</summary>
    /// <remarks>moscow: should; command: Project.MarkSyncQueued; authz: ProjectAccess</remarks>
    [HttpPost("projects/{projectId:guid}/repository/sync", Name = "SyncProjectRepository")]
    [ProducesResponseType<RepositoryLinkDto>(StatusCodes.Status202Accepted)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [EnableRateLimiting(AuthPolicies.RepositorySyncRateLimit)]
    public async Task<IActionResult> SyncProjectRepository(Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await repositories.SyncAsync(new ProjectId(projectId), clock.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, value => AcceptedAtRoute("GetProjectRepository", new { projectId }, value.ToDto()));
    }

    /// <summary>List the branches of the linked repository as of the last successful sync.</summary>
    /// <remarks>moscow: should; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/repository/branches", Name = "ListProjectRepositoryBranches")]
    [ProducesResponseType<RepositoryBranchList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ListProjectRepositoryBranches(Guid projectId, CancellationToken cancellationToken = default)
    {
        var result = await repositories.ListBranchesAsync(new ProjectId(projectId), cancellationToken);
        return result.ToActionResult(HttpContext, items => Ok(new RepositoryBranchList
        {
            Items = items.Select(b => new RepositoryBranchDto
            { Name = b.Name, HeadCommit = b.HeadCommit, LastCommitAt = b.LastCommitAt, IsDefault = b.IsDefault }).ToList()
        }));
    }

    // The request's validation attribute lets only an absent value, null or a string through (review 1 R1-04). In both
    // operations a blank string means "no token": nothing stored on Link, cleared on Update.
    private static string? CredentialText(System.Text.Json.JsonElement value) =>
        value.ValueKind == System.Text.Json.JsonValueKind.String ? value.GetString() : null;

    private static CredentialInput CredentialUpdate(System.Text.Json.JsonElement value) => value.ValueKind switch
    {
        System.Text.Json.JsonValueKind.Undefined => CredentialInput.Keep,
        System.Text.Json.JsonValueKind.String when !string.IsNullOrWhiteSpace(value.GetString()) => new CredentialInput.ReplaceInput(value.GetString()!),
        _ => CredentialInput.Clear,
    };

    private static string ErrorField(TaskPilot.Domain.Common.Results.DomainError error) =>
        error.Code switch
        {
            "Common.BranchNameInvalid" => "defaultBranch",
            "Projects.AgentPushNeedsCredential" => "allowAgentPush",
            _ => "url",
        };
}

internal static class ProjectRepositoryDtoMapping
{
    public static RepositoryLinkDto ToDto(this ProjectRepositorySnapshot value) => new()
    {
        Id = value.Id,
        Url = value.Url,
        DefaultBranch = value.DefaultBranch,
        HasCredentials = value.HasCredentials,
        AllowAgentPush = value.AllowAgentPush,
        LastSyncedAt = value.LastSyncedAt,
        SyncStatus = value.SyncStatus.ToString(),
        LastSyncError = value.LastSyncError,
        HeadCommit = value.HeadCommit,
        RepositorySizeBytes = value.RepositorySizeBytes,
        SyncStale = value.SyncStale,
    };
}
