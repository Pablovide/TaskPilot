using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ModelBinding;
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
        // The action streams the body with MultipartReader. The form value providers would read (and buffer) the whole multipart
        // form during model binding, leaving Request.Body at its end, so the action would find no `file` part. A resource filter runs
        // before model binding, which is the only place they can be taken out (lead fix, task 3.4 phase 5: every upload answered 400).
        context.ValueProviderFactories.RemoveType<FormValueProviderFactory>();
        context.ValueProviderFactories.RemoveType<FormFileValueProviderFactory>();
        context.ValueProviderFactories.RemoveType<JQueryFormValueProviderFactory>();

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
