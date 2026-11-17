using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Admin;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Controllers.Admin;

[Produces("application/json")]
public sealed class UsersController : ApiControllerBase
{
    /// <summary>Create a user</summary>
    /// <remarks>
    /// moscow: must; command: User.Create; authz: Administrator.
    /// Response header on 201: Location.
    /// </remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("admin/users", Name = "CreateUser")]
    [ProducesResponseType<UserDto>(StatusCodes.Status201Created)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<UserDto> CreateUser([FromBody] CreateUserRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>List users</summary>
    /// <remarks>moscow: must; command: query; authz: Administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpGet("admin/users", Name = "ListUsers")]
    [ProducesResponseType<UserPage>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<UserPage> ListUsers(
        [FromQuery, Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null,
        [FromQuery] Role? role = null,
        [FromQuery] bool? isActive = null)
    {
        return NotImplementedYet();
    }

    /// <summary>Get a user</summary>
    /// <remarks>moscow: must; command: query; authz: Administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpGet("admin/users/{userId:guid}", Name = "GetUser")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<UserDto> GetUser(Guid userId)
    {
        return NotImplementedYet();
    }

    /// <summary>Set a user's global role</summary>
    /// <remarks>moscow: must; command: User.ChangeRole; authz: Administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPut("admin/users/{userId:guid}/role", Name = "ChangeUserRole")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<UserDto> ChangeUserRole(Guid userId, [FromBody] ChangeRoleRequest request)
    {
        return NotImplementedYet();
    }

    /// <summary>Deactivate a user</summary>
    /// <remarks>moscow: must; command: User.Deactivate; authz: Administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("admin/users/{userId:guid}/deactivation", Name = "DeactivateUser")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<UserDto> DeactivateUser(Guid userId)
    {
        return NotImplementedYet();
    }

    /// <summary>Reactivate a user</summary>
    /// <remarks>moscow: should; command: User.Reactivate; authz: Administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpPost("admin/users/{userId:guid}/reactivation", Name = "ReactivateUser")]
    [ProducesResponseType<UserDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<UserDto> ReactivateUser(Guid userId)
    {
        return NotImplementedYet();
    }
}
