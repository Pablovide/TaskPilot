using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Http;

/// <summary>
/// A problem response that always carries <c>application/problem+json</c>. A plain <see cref="ObjectResult"/> goes through
/// content negotiation, which falls back to <c>application/json</c> when the client sends <c>Accept: application/json</c>
/// or the action declares <c>[Produces("application/json")]</c>.
/// </summary>
public sealed class ProblemObjectResult : ObjectResult
{
    public ProblemObjectResult(ApiProblem problem)
        : base(problem)
    {
        StatusCode = problem.Status;
        ContentTypes.Add(ProblemContentType.Value);
    }

    public override Task ExecuteResultAsync(ActionContext context) =>
        ProblemResponses.WriteAsync(context.HttpContext, (ApiProblem)Value!);
}
