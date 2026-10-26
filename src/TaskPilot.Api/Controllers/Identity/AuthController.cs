using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Identity;

namespace TaskPilot.Api.Controllers.Identity;

[Produces("application/json")]
public sealed class AuthController : ApiControllerBase
{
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
    public ActionResult<AuthSession> Login([FromBody] LoginRequest request)
    {
        return NotImplementedYet();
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
    public ActionResult<AuthSession> RefreshSession([FromHeader(Name = "X-Requested-With")] string xRequestedWith)
    {
        return NotImplementedYet();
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
    public IActionResult Logout([FromHeader(Name = "X-Requested-With")] string xRequestedWith)
    {
        return NotImplementedYet();
    }
}
