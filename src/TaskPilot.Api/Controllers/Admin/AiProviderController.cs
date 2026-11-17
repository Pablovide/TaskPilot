using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Admin;
using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Controllers.Admin;

[Produces("application/json")]
public sealed class AiProviderController : ApiControllerBase
{
    /// <summary>Get the AI provider configuration</summary>
    /// <remarks>moscow: must; command: query; authz: Administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpGet("admin/ai-provider", Name = "GetAiProvider")]
    [ProducesResponseType<AiProvider>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<AiProvider> GetAiProvider()
    {
        return NotImplementedYet();
    }

    /// <summary>Create or replace the AI provider configuration</summary>
    /// <remarks>
    /// moscow: must; command: AiProviderConfig.Configure | AiProviderConfig.Update; authz: Administrator.
    /// Response header on 201: Location.
    /// </remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPut("admin/ai-provider", Name = "ConfigureAiProvider")]
    [ProducesResponseType<AiProvider>(StatusCodes.Status200OK)]
    [ProducesResponseType<AiProvider>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<AiProvider> ConfigureAiProvider([FromBody] ConfigureAiProviderRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>Check connectivity to the configured AI provider</summary>
    /// <remarks>moscow: should; command: query; authz: Administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("admin/ai-provider/test", Name = "TestAiProvider")]
    [ProducesResponseType<AiProviderTestResult>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<AiProviderTestResult> TestAiProvider()
    {
        return NotImplementedYet();
    }
}
