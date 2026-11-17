using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Api.Contracts.Projects;

/// <summary>The request field a team or project validation error belongs to, so a 400 carries <c>errors[field]</c> (conventions 2.1).</summary>
internal static class ProjectErrorFields
{
    public static string? For(DomainError error) => error.Code switch
    {
        "Projects.NameInvalid" or "Identity.TeamNameInvalid" => "name",
        "Projects.KeyInvalid" => "key",
        "Projects.DescriptionTooLong" => "description",
        "Projects.CursorInvalid" => "cursor",
        _ => null,
    };

    /// <summary>The shared Result mapping with the field of the failing error filled in.</summary>
    public static IActionResult ToFieldResult<T>(this Result<T> result, HttpContext http, Func<T, IActionResult> onSuccess) =>
        result.IsSuccess ? onSuccess(result.Value) : result.Error.ToProblem(http, For(result.Error));

    public static IActionResult ToFieldResult(this Result result, HttpContext http, Func<IActionResult> onSuccess) =>
        result.IsSuccess ? onSuccess() : result.Error.ToProblem(http, For(result.Error));
}
