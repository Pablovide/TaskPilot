using Microsoft.AspNetCore.Mvc;

namespace TaskPilot.Api.Contracts.Common;

/// <summary>Declares an <c>application/problem+json</c> error response (contract R2).</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = true)]
public sealed class ProblemResponseAttribute(int statusCode)
    : ProducesResponseTypeAttribute(typeof(ApiProblem), statusCode, ProblemContentType.Value);

/// <summary>Declares the 400 validation problem with an <c>errors</c> map.</summary>
[AttributeUsage(AttributeTargets.Method | AttributeTargets.Class, AllowMultiple = false)]
public sealed class ValidationProblemResponseAttribute()
    : ProducesResponseTypeAttribute(typeof(ValidationApiProblem), StatusCodes.Status400BadRequest, ProblemContentType.Value);
