using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Controllers;

/// <summary>
/// Base for the contract controllers. Actions only declare the contract surface (route, operationId, request and response
/// types); they return <see cref="NotImplementedYet"/> until the application logic is built.
/// </summary>
[ApiController]
[Route(ApiRoutes.Prefix)]
public abstract class ApiControllerBase : ControllerBase
{
    protected ObjectResult NotImplementedYet() =>
        new(new ApiProblem
        {
            Type = "about:blank",
            Title = "Not implemented",
            Status = StatusCodes.Status501NotImplemented,
            Detail = "The contract is exposed but this operation has no implementation yet.",
            Code = "Common.NotImplemented",
            TraceId = HttpContext.TraceIdentifier,
        })
        {
            StatusCode = StatusCodes.Status501NotImplemented,
            ContentTypes = { ProblemContentType.Value },
        };
}
