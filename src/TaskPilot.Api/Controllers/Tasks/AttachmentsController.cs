using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed class AttachmentsController : ApiControllerBase
{
    /// <summary>List the attachments of a task</summary>
    /// <remarks>moscow: should; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/attachments", Name = "ListAttachments")]
    [Produces("application/json")]
    [ProducesResponseType<AttachmentList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<AttachmentList> ListAttachments([FromRoute] Guid taskId)
    {
        return NotImplementedYet();
    }

    /// <summary>Upload an attachment</summary>
    /// <remarks>
    /// moscow: should; command: TaskItem.AddAttachment; authz: ProjectAccess.
    /// Maximum size 10485760 bytes. Response headers: Location.
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/attachments", Name = "UploadAttachment")]
    [Consumes("multipart/form-data")]
    [Produces("application/json")]
    [ProducesResponseType<AttachmentDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status413PayloadTooLarge)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<AttachmentDto> UploadAttachment([FromRoute] Guid taskId, IFormFile file)
    {
        return NotImplementedYet();
    }

    /// <summary>Download an attachment</summary>
    /// <remarks>
    /// moscow: should; command: query; authz: ProjectAccess.
    /// Response headers: Content-Disposition, Content-Length.
    /// </remarks>
    [HttpGet("tasks/{taskId:guid}/attachments/{attachmentId:guid}/content", Name = "DownloadAttachment")]
    [Produces("application/octet-stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public IActionResult DownloadAttachment([FromRoute] Guid taskId, [FromRoute] Guid attachmentId)
    {
        return NotImplementedYet();
    }
}
