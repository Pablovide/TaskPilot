using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Http;

/// <summary>Anti-CSRF marker required on the cookie-authenticated calls (ADR 0032).</summary>
public static class RequestedWithHeader
{
    public const string Name = "X-Requested-With";

    public const string Value = "TaskPilot";

    /// <summary>Returns the 400 problem when the header is missing or different, otherwise null.</summary>
    public static ObjectResult? Reject(HttpContext http, string? headerValue)
    {
        if (string.Equals(headerValue, Value, StringComparison.Ordinal))
        {
            return null;
        }

        var problem = ProblemResponses.Create(
            http,
            StatusCodes.Status400BadRequest,
            ProblemResponses.ValidationCode,
            "Validation failed",
            new Dictionary<string, string[]> { ["xRequestedWith"] = [$"The {Name} header must be {Value}."] });
        return new ObjectResult(problem) { StatusCode = StatusCodes.Status400BadRequest, ContentTypes = { ProblemContentType.Value } };
    }
}
