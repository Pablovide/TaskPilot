using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Identity;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Identity.Auth;

namespace TaskPilot.Api.Controllers.Identity;

[Produces("application/json")]
public sealed class MeController(AuthService auth, ICurrentUser currentUser) : ApiControllerBase
{
    /// <summary>Get the authenticated user's profile</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated.</remarks>
    [HttpGet("me", Name = "GetMe")]
    [ProducesResponseType<MeDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public async Task<IActionResult> GetMe(CancellationToken cancellationToken)
    {
        var result = await auth.GetMeAsync(currentUser.UserId, cancellationToken);
        return result.ToActionResult(HttpContext, user => Ok(user.ToMeDto()));
    }

    /// <summary>Change the caller's password</summary>
    /// <remarks>moscow: should; command: User.ChangePassword; authz: Authenticated.</remarks>
    [HttpPut("me/password", Name = "ChangeMyPassword")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public IActionResult ChangeMyPassword([FromBody] ChangePasswordRequest request)
    {
        return NotImplementedYet();
    }
}
