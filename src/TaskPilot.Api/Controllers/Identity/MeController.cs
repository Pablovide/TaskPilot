using Microsoft.AspNetCore.RateLimiting;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Admin;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Identity;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Api.Controllers.Identity;

[Produces("application/json")]
public sealed class MeController(
    AuthService auth, UserCommands commands, ICurrentUser currentUser, TimeProvider clock, IWebHostEnvironment environment)
    : ApiControllerBase
{
    /// <summary>Get the authenticated user's profile</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated.</remarks>
    [HttpGet("me", Name = "GetMe")]
    [ProducesResponseType<MeDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        var result = await auth.GetMeAsync(currentUser.UserId, cancellationToken);
        return result.ToActionResult(HttpContext, user => Ok(user.ToMeDto()));
    }

    /// <summary>Change the caller's password</summary>
    /// <remarks>
    /// moscow: should; command: User.ChangePassword; authz: Authenticated.
    /// Response header on 204: Set-Cookie clearing tp_refresh.
    /// </remarks>
    [HttpPut("me/password", Name = "ChangeMyPassword")]
    [EnableRateLimiting(AuthPolicies.PasswordRateLimit)]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ChangeMyPassword(
        [FromBody] ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.ChangeMyPasswordAsync(
            currentUser.UserId, request.CurrentPassword, request.NewPassword, clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure)
        {
            var field = result.Error.Code == "Identity.PasswordPolicy" ? "newPassword" : UserErrorFields.For(result.Error);
            return result.Error.ToProblem(HttpContext, field);
        }

        // Every session is revoked (U4), including this one: the dead refresh cookie must not stay in the browser.
        RefreshCookie.Clear(Response, !environment.IsDevelopment());
        return NoContent();
    }
}
