using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Admin;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Agents.Providers;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Api.Controllers.Admin;

[Produces("application/json")]
public sealed class AiProviderController(
    AiProviderQueries queries,
    AiProviderCommands commands,
    AiProviderTester tester,
    ICurrentUser currentUser,
    TimeProvider clock) : ApiControllerBase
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
    public async Task<IActionResult> GetAiProvider(CancellationToken cancellationToken = default)
    {
        var result = await queries.GetAsync(cancellationToken);
        return result.ToActionResult(HttpContext, provider => Ok(provider.ToAiProvider()));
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
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ConfigureAiProvider(
        [FromBody] ConfigureAiProviderRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.ConfigureAsync(
            currentUser.UserId,
            currentUser.Role,
            request.Kind,
            request.Model,
            request.Endpoint,
            request.ApiKey,
            request.MaxTokensPerRun,
            clock.GetUtcNow(),
            request.CredentialKind,
            request.MaxUsdPerCall,
            cancellationToken);
        return result.IsSuccess
            ? result.Value.Created
                ? Created($"/{ApiRoutes.Prefix}/admin/ai-provider", result.Value.Provider.ToAiProvider())
                : Ok(result.Value.Provider.ToAiProvider())
            : result.Error.ToProblem(HttpContext, AiProviderErrorFields.For(result.Error));
    }

    /// <summary>Check connectivity to the configured AI provider</summary>
    /// <remarks>moscow: should; command: query; authz: Administrator. Rate limited: 5 per minute per administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [EnableRateLimiting(AuthPolicies.AiProviderTestRateLimit)]
    [HttpPost("admin/ai-provider/test", Name = "TestAiProvider")]
    [ProducesResponseType<AiProviderTestResult>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> TestAiProvider(CancellationToken cancellationToken = default)
    {
        var result = await tester.TestAsync(cancellationToken);
        return result.ToActionResult(HttpContext, outcome => Ok(outcome.ToAiProviderTestResult()));
    }
}
