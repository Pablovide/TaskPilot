using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Projects;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Projects.Queries;

namespace TaskPilot.Api.Controllers.Projects;

public sealed class ProjectMembersController(ProjectDetailQueries queries) : ApiControllerBase
{
    /// <summary>List the users who can work on a project.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("projects/{projectId:guid}/members", Name = "ListProjectMembers")]
    [ProducesResponseType<CursorPage<ProjectMember>>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ListProjectMembers(
        Guid projectId,
        [FromQuery, Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null,
        CancellationToken cancellationToken = default)
    {
        var result = await queries.ListMembersAsync(new ProjectId(projectId), limit, cursor, cancellationToken);
        return result.ToFieldResult(
            HttpContext, page => Ok(new CursorPage<ProjectMember>(page.Items.Select(m => m.ToProjectMember()).ToList(), page.NextCursor)));
    }
}
