using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Net.Http.Headers;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Common.Storage;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;

namespace TaskPilot.Api.Controllers.Tasks;

public sealed partial class AttachmentsController(
    AttachmentCommands commands,
    ICurrentUser currentUser,
    TimeProvider timeProvider,
    ILogger<AttachmentsController> logger,
    IAttachmentStorage storage) : ApiControllerBase
{
    private const string FilePartName = "file";

    /// <summary>List the attachments of a task</summary>
    /// <remarks>moscow: should; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/attachments", Name = "ListAttachments")]
    [Produces("application/json")]
    [ProducesResponseType<AttachmentList>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ListAttachments([FromRoute] Guid taskId, CancellationToken cancellationToken = default)
    {
        var result = await commands.ListAsync(taskId, CurrentCommandUser(), cancellationToken);
        return result.ToActionResult(HttpContext, items => Ok(new AttachmentList(items.Select(a => a.ToAttachmentDto()).ToList())));
    }

    /// <summary>Upload an attachment</summary>
    /// <remarks>
    /// moscow: should; command: TaskItem.AddAttachment; authz: ProjectAccess.
    /// Maximum size 10485760 bytes. Response headers: Location.
    /// </remarks>
    // DECISION (C11): the body is read with MultipartReader, not IFormFile. IFormFile binds before the action (the guard would run
    // after the whole body was read and spooled to a temp file), and an oversize body surfaces as a model-state error instead of an
    // exception. Streaming reads the first bytes only after the guard of the service has passed, copies the part straight to
    // storage, and every oversize path lands in the same catch. The OpenAPI body comes from [MultipartFileBody] (Program.cs).
    [HttpPost("tasks/{taskId:guid}/attachments", Name = "UploadAttachment")]
    [UploadSizeLimit]
    [MultipartFileBody(FilePartName)]
    [Produces("application/json")]
    [ProducesResponseType<AttachmentDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status413PayloadTooLarge)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> UploadAttachment([FromRoute] Guid taskId, CancellationToken cancellationToken = default)
    {
        try
        {
            if (!TryCreateReader(out var reader))
            {
                return Invalid();
            }

            while (await reader.ReadNextSectionAsync(cancellationToken) is { } section)
            {
                var disposition = section.GetContentDispositionHeader();
                if (disposition is null || !disposition.IsFileDisposition()
                    || !string.Equals(HeaderUtilities.RemoveQuotes(disposition.Name).Value, FilePartName, StringComparison.Ordinal))
                {
                    continue;
                }

                var fileName = disposition.FileNameStar.HasValue
                    ? disposition.FileNameStar.Value
                    : HeaderUtilities.RemoveQuotes(disposition.FileName).Value;
                var result = await commands.UploadAsync(
                    taskId, fileName, section.ContentType, section.Body, declaredLength: null, CurrentCommandUser(),
                    timeProvider.GetUtcNow(), cancellationToken);
                return result.ToActionResult(HttpContext, attachment => Created(
                    $"/api/v1/tasks/{taskId}/attachments/{attachment.Id}/content", attachment.ToAttachmentDto()), FilePartName);
            }

            return Invalid();
        }
        catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
        {
            // Kestrel: the body crossed the request limit while it was read (chunked, or a declared length that was a lie).
            return TaskErrors.AttachmentTooLarge.ToProblem(HttpContext);
        }
        catch (InvalidDataException)
        {
            // Malformed multipart (bad boundary, oversized part headers). DECISION: never a size breach: the reader's own per-part body
            // limit is switched off (BodyLengthLimit = null) because it trips on a whole buffer read, before the storage cap counts the
            // byte that crosses 10 MiB; the size is enforced by the request limit, the declared length and the storage cap, all 413.
            return Invalid();
        }
        catch (IOException ex) when (ex.Message.StartsWith("Unexpected end of Stream", StringComparison.Ordinal))
        {
            // The reader's message for a body that ends inside a part (truncated or aborted upload). Other IOExceptions (disk) stay 500.
            return Invalid();
        }
    }

    /// <summary>Download an attachment</summary>
    /// <remarks>
    /// moscow: should; command: query; authz: ProjectAccess.
    /// Response headers: Content-Disposition, Content-Length.
    /// </remarks>
    // DECISION (A5): no Range support: the file is returned with FileStreamResult without range processing, no Accept-Ranges header.
    [HttpGet("tasks/{taskId:guid}/attachments/{attachmentId:guid}/content", Name = "DownloadAttachment")]
    [Produces("application/octet-stream")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> DownloadAttachment(
        [FromRoute] Guid taskId, [FromRoute] Guid attachmentId, CancellationToken cancellationToken = default)
    {
        var result = await commands.OpenDownloadAsync(taskId, attachmentId, cancellationToken);
        if (result.IsFailure)
        {
            if (result.Error == TaskErrors.AttachmentContentMissing)
            {
                LogContentMissing(logger, taskId, attachmentId);
            }

            return result.Error.ToProblem(HttpContext);
        }

        var download = result.Value;
        // Always a download, never inline; the browser must not sniff a different type (stored XSS through an uploaded html file).
        Response.Headers.ContentDisposition = ContentDispositionHeader.Attachment(download.FileName);
        Response.Headers.XContentTypeOptions = "nosniff";
        Response.ContentLength = download.Content.CanSeek ? download.Content.Length : download.SizeBytes;
        var contentType = MediaTypeHeaderValue.TryParse(download.ContentType, out _) ? download.ContentType : AttachmentCommands.DefaultContentType;
        return new FileStreamResult(download.Content, contentType);
    }

    /// <summary>Remove an attachment</summary>
    /// <remarks>
    /// moscow: should; command: TaskItem.RemoveAttachment; authz: ProjectAccess.
    /// Requires If-Match with the task ETag.
    /// </remarks>
    [HttpDelete("tasks/{taskId:guid}/attachments/{attachmentId:guid}", Name = "RemoveAttachment")]
    [Produces("application/json")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status412PreconditionFailed)]
    [ProblemResponse(StatusCodes.Status428PreconditionRequired)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RemoveAttachment(
        [FromRoute] Guid taskId, [FromRoute] Guid attachmentId, [FromHeader(Name = IfMatchHeader.Name)] string? ifMatch = null)
    {
        if (!IfMatchHeader.TryParse(ifMatch, HttpContext, out var expectedVersion, out var problem)) return problem;
        var result = await commands.RemoveAsync(taskId, attachmentId, expectedVersion, CurrentCommandUser(), timeProvider.GetUtcNow());
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        // DECISION: the domain command returns the removed storage key only after SaveCheckedAsync commits; the Api owns physical
        // storage I/O and warning logs, so a failed delete cannot roll back metadata or change the 204 response.
        try
        {
            await storage.DeleteAsync(result.Value, CancellationToken.None);
        }
        catch (Exception)
        {
            LogAttachmentFileDeleteFailed(logger, taskId, attachmentId);
        }
        return NoContent();
    }

    private bool TryCreateReader(out MultipartReader reader)
    {
        reader = null!;
        if (!MediaTypeHeaderValue.TryParse(Request.ContentType, out var mediaType)
            || !mediaType.MediaType.Equals("multipart/form-data", StringComparison.OrdinalIgnoreCase)
            || HeaderUtilities.RemoveQuotes(mediaType.Boundary).Value is not { Length: > 0 } boundary)
        {
            return false;
        }

        reader = new MultipartReader(boundary, Request.Body) { BodyLengthLimit = null };
        return true;
    }

    private ObjectResult Invalid() => TaskErrors.AttachmentInvalid.ToProblem(HttpContext, FilePartName);

    private CommandUser CurrentCommandUser() => new(currentUser.UserId, currentUser.Role == Role.Admin);

    [LoggerMessage(EventId = 10, Level = LogLevel.Warning,
        Message = "Attachment content missing: task {TaskId} attachment {AttachmentId} has a row but no stored file")]
    private static partial void LogContentMissing(ILogger logger, Guid taskId, Guid attachmentId);

    [LoggerMessage(EventId = 11, Level = LogLevel.Warning,
        Message = "AttachmentFileDeleteFailed task {TaskId} attachment {AttachmentId}")]
    private static partial void LogAttachmentFileDeleteFailed(ILogger logger, Guid taskId, Guid attachmentId);
}
