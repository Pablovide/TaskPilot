using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using TaskPilot.Domain.Tasks;
using TaskPilot.Domain.Tasks.Commands;

namespace TaskPilot.Api.Http;

/// <summary>
/// The request size limit of the upload action (A5, C11, ADR 0090): the configured maximum file size plus
/// <see cref="MultipartOverheadBytes"/> of multipart framing. It is the <c>[RequestSizeLimit]</c> of the contract bound to
/// <c>Attachments:MaxSizeBytes</c> (through <see cref="AttachmentLimits"/>) because an attribute argument cannot read configuration and
/// the limit must have one source. Kestrel then refuses a body that crosses it mid-read (BadHttpRequestException 413), and a declared
/// Content-Length above it is refused here, before any byte is read, with the same 413 <c>Tasks.AttachmentTooLarge</c> problem.
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public sealed class UploadSizeLimitAttribute : Attribute, IResourceFilter
{
    public const long MultipartOverheadBytes = 64 * 1024;

    public void OnResourceExecuting(ResourceExecutingContext context)
    {
        var http = context.HttpContext;
        var limit = http.RequestServices.GetRequiredService<AttachmentLimits>().MaxSizeBytes + MultipartOverheadBytes;

        // Null under TestServer (no such feature); the declared-length and storage checks still apply.
        var feature = http.Features.Get<IHttpMaxRequestBodySizeFeature>();
        if (feature is { IsReadOnly: false })
        {
            feature.MaxRequestBodySize = limit;
        }

        if (http.Request.ContentLength > limit)
        {
            context.Result = TaskErrors.AttachmentTooLarge.ToProblem(http);
        }
    }

    public void OnResourceExecuted(ResourceExecutedContext context)
    {
    }
}
