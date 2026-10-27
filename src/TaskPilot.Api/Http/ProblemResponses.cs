using System.Diagnostics;
using System.Text.Json;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Http;

/// <summary>Builds and writes RFC 9457 problems with the contract extensions (ADR 0031).</summary>
public static class ProblemResponses
{
    public const string UnexpectedCode = "Common.Unexpected";

    public const string ValidationCode = "Validation.Failed";

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public static ApiProblem Create(
        HttpContext http, int status, string code, string title, IDictionary<string, string[]>? errors = null)
    {
        var traceId = Activity.Current?.Id ?? http.TraceIdentifier;
        if (errors is not null)
        {
            return new ValidationApiProblem
            {
                Type = "about:blank",
                Title = title,
                Status = status,
                Code = code,
                TraceId = traceId,
                Errors = new Dictionary<string, string[]>(errors),
            };
        }

        return new ApiProblem { Type = "about:blank", Title = title, Status = status, Code = code, TraceId = traceId };
    }

    public static Task WriteAsync(HttpContext http, ApiProblem problem)
    {
        http.Response.StatusCode = problem.Status ?? StatusCodes.Status500InternalServerError;
        return http.Response.WriteAsJsonAsync(problem, problem.GetType(), JsonOptions, ProblemContentType.Value, http.RequestAborted);
    }
}
