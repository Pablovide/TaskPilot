using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TaskPilot.Api.Auth;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Identity;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Api.Controllers.Identity;

[Produces("application/json")]
[AllowAnonymous]
public sealed class AuthController(AuthService auth, TimeProvider clock, IWebHostEnvironment environment) : ApiControllerBase
{
    private bool SecureCookie => !environment.IsDevelopment();

    /// <summary>Sign in with email and password</summary>
    /// <remarks>
    /// moscow: must; command: User.IssueRefreshToken; authz: Anonymous.
    /// Response header on 200: Set-Cookie (tp_refresh).
    /// </remarks>
    [HttpPost("auth/login", Name = "Login")]
    [ProducesResponseType<AuthSession>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    [EnableRateLimiting(AuthPolicies.LoginRateLimit)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var result = await auth.LoginAsync(request.Email, request.Password, clock.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, WriteSession, field: "email");
    }

    /// <summary>Rotate the refresh token and get a new access token</summary>
    /// <remarks>
    /// moscow: must; command: User.RotateRefreshToken; authz: Anonymous.
    /// Response header on 200: Set-Cookie (tp_refresh); on 401: Set-Cookie clearing the cookie.
    /// </remarks>
    [HttpPost("auth/refresh", Name = "RefreshSession")]
    [ProducesResponseType<AuthSession>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    [EnableRateLimiting(AuthPolicies.RefreshRateLimit)]
    public async Task<IActionResult> RefreshSession(
        [FromHeader(Name = RequestedWithHeader.Name)] string xRequestedWith, CancellationToken cancellationToken)
    {
        var rejected = RequestedWithHeader.Reject(HttpContext, xRequestedWith);
        if (rejected is not null)
        {
            return rejected;
        }

        var result = await auth.RefreshAsync(Request.Cookies[RefreshCookie.Name], clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure)
        {
            // A dead token must not stay in the browser (identity.yaml, RefreshSession).
            RefreshCookie.Clear(Response, SecureCookie);
        }

        return result.ToActionResult(HttpContext, WriteSession);
    }

    /// <summary>End the session</summary>
    /// <remarks>
    /// moscow: must; command: User.RevokeAllRefreshTokens; authz: Anonymous.
    /// Response header on 204: Set-Cookie clearing tp_refresh.
    /// </remarks>
    [HttpPost("auth/logout", Name = "Logout")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    [EnableRateLimiting(AuthPolicies.RefreshRateLimit)]
    public async Task<IActionResult> Logout(
        [FromHeader(Name = RequestedWithHeader.Name)] string xRequestedWith, CancellationToken cancellationToken)
    {
        var rejected = RequestedWithHeader.Reject(HttpContext, xRequestedWith);
        if (rejected is not null)
        {
            return rejected;
        }

        var result = await auth.LogoutAsync(Request.Cookies[RefreshCookie.Name], clock.GetUtcNow(), cancellationToken);
        RefreshCookie.Clear(Response, SecureCookie);
        return result.ToActionResult(HttpContext, NoContent);
    }

    private OkObjectResult WriteSession(AuthSessionResult session)
    {
        RefreshCookie.Append(Response, session.RefreshToken, session.RefreshTokenExpiresAt, clock.GetUtcNow(), SecureCookie);
        return Ok(session.ToAuthSession());
    }
}
