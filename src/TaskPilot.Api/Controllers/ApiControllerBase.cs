using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Http;

namespace TaskPilot.Api.Controllers;

/// <summary>
/// Base for the contract controllers. Actions only declare the contract surface (route, operationId, request and response
/// types); they return <see cref="NotImplementedYet"/> until the application logic is built.
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix)]
public abstract class ApiControllerBase : ControllerBase
{
    // Always application/problem+json (ProblemObjectResult), whatever Accept or [Produces] say (3.2 lead fix M10).
    protected ObjectResult NotImplementedYet()
    {
        var problem = ProblemResponses.Create(HttpContext, StatusCodes.Status501NotImplemented, "Common.NotImplemented", "Not implemented");
        problem.Detail = "The contract is exposed but this operation has no implementation yet.";
        return new ProblemObjectResult(problem);
    }
}
