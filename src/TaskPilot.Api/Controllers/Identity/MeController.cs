using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Contracts.Identity;

namespace TaskPilot.Api.Controllers.Identity;

[Produces("application/json")]
public sealed class MeController : ApiControllerBase
{
    /// <summary>Get the authenticated user's profile</summary>
    /// <remarks>moscow: must; command: query; authz: Authenticated.</remarks>
    [HttpGet("me", Name = "GetMe")]
    [ProducesResponseType<MeDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<MeDto> GetMe()
    {
        return NotImplementedYet();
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
