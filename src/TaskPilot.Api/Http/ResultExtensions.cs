using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Api.Http;

/// <summary>The one Result to HTTP mapping (ADR 0031, docs/api/conventions.md 2.1 and 2.2).</summary>
public static class ResultExtensions
{
    // Credentials that cannot be used are authentication failures, not missing or forbidden resources (conventions 2.2).
    private static readonly HashSet<string> Unauthorized =
    [
        "Identity.InvalidCredentials",
        "Identity.TokenNotFound",
        "Identity.TokenExpired",
        "Identity.TokenRevoked",
        "Identity.UserInactive",
        "Auth.RefreshTokenMissing",
        "Auth.Unauthenticated",
    ];

    // R13: the domain refuses an oversized attachment as a Validation error, the contract answers it with 413 and the same code.
    private const string AttachmentTooLargeCode = "Tasks.AttachmentTooLarge";

    public static int ToStatusCode(this DomainError error) =>
        Unauthorized.Contains(error.Code)
            ? StatusCodes.Status401Unauthorized
            : error.Code == AttachmentTooLargeCode
            ? StatusCodes.Status413PayloadTooLarge
            : error.Type switch
            {
                ErrorType.Validation => StatusCodes.Status400BadRequest,
                ErrorType.NotFound => StatusCodes.Status404NotFound,
                ErrorType.Conflict => StatusCodes.Status409Conflict,
                ErrorType.Forbidden => StatusCodes.Status403Forbidden,
                ErrorType.PreconditionFailed => StatusCodes.Status412PreconditionFailed,
                ErrorType.PreconditionRequired => StatusCodes.Status428PreconditionRequired,
                _ => StatusCodes.Status500InternalServerError,
            };

    /// <summary>Maps a failure to a problem. <paramref name="field"/> names the request field a Validation error belongs to.</summary>
    public static ObjectResult ToProblem(this DomainError error, HttpContext http, string? field = null)
    {
        var status = error.ToStatusCode();
        ApiProblem problem;

        if (status == StatusCodes.Status500InternalServerError)
        {
            // 5xx never leaks: the domain code is logged with the trace id, only Common.Unexpected is published.
            problem = ProblemResponses.Create(http, status, ProblemResponses.UnexpectedCode, "An unexpected error occurred");
            ApiLog.UnexpectedDomainFailure(
                http.RequestServices.GetRequiredService<ILoggerFactory>().CreateLogger("TaskPilot.Api.Http"), error.Code, problem.TraceId);
        }
        else
        {
            var errors = status == StatusCodes.Status400BadRequest && field is not null
                ? new Dictionary<string, string[]> { [field] = [error.Description] }
                : null;
            problem = ProblemResponses.Create(http, status, error.Code, error.Description, errors);
        }

        return new ProblemObjectResult(problem);
    }

    public static IActionResult ToActionResult<T>(
        this Result<T> result, HttpContext http, Func<T, IActionResult> onSuccess, string? field = null) =>
        result.IsSuccess ? onSuccess(result.Value) : result.Error.ToProblem(http, field);

    public static IActionResult ToActionResult(
        this Result result, HttpContext http, Func<IActionResult> onSuccess, string? field = null) =>
        result.IsSuccess ? onSuccess() : result.Error.ToProblem(http, field);
}
