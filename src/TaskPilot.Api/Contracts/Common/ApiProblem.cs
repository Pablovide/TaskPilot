using Microsoft.AspNetCore.Mvc;

namespace TaskPilot.Api.Contracts.Common;

/// <summary>RFC 9457 problem details with the contract extensions (<c>code</c>, <c>traceId</c>).</summary>
public class ApiProblem : ProblemDetails
{
    /// <summary>Stable <c>DomainError.Code</c> or API-layer code, for example <c>Tasks.InvalidTransition</c>.</summary>
    public string Code { get; set; } = string.Empty;

    public string TraceId { get; set; } = string.Empty;
}

/// <summary>Problem with per-field validation messages (400).</summary>
public class ValidationApiProblem : ApiProblem
{
    public Dictionary<string, string[]> Errors { get; set; } = [];
}
