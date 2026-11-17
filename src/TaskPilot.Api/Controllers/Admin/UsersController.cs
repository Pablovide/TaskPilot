using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Authorization;
using TaskPilot.Api.Auth;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Admin;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Api.Controllers.Admin;

[Produces("application/json")]
public sealed class UsersController(
    UserCommands commands, UserQueries queries, ICurrentUser currentUser, TimeProvider clock) : ApiControllerBase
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
    public async Task<IActionResult> CreateUser([FromBody] CreateUserRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.CreateAsync(
            currentUser.UserId, request.Email, request.DisplayName, request.Password, request.Role, clock.GetUtcNow(), cancellationToken);
        return result.IsSuccess
            ? Created($"/{ApiRoutes.Prefix}/admin/users/{result.Value.Id.Value}", result.Value.ToUserDto())
            : result.Error.ToProblem(HttpContext, UserErrorFields.For(result.Error));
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
    public async Task<IActionResult> ListUsers(
        [FromQuery, Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null,
        [FromQuery] Role? role = null,
        [FromQuery] bool? isActive = null,
        CancellationToken cancellationToken = default)
    {
        var result = await queries.ListAsync(role, isActive, limit, cursor, cancellationToken);
        return result.ToActionResult(HttpContext, page => Ok(page.ToUserPage()), "cursor");
    }

    /// <summary>Get a user</summary>
    /// <remarks>moscow: must; command: query; authz: Administrator.</remarks>
    [Authorize(Policy = AuthPolicies.AdminOnly)]
    [HttpGet("admin/users/{userId:guid}", Name = "GetUser")]
    [ProducesResponseType<UserDetailDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status403Forbidden)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetUser(Guid userId, CancellationToken cancellationToken = default)
    {
        var result = await queries.GetAsync(userId, cancellationToken);
        return result.ToActionResult(HttpContext, user => Ok(user.ToUserDetailDto()));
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
    public async Task<IActionResult> ChangeUserRole(
        Guid userId, [FromBody] ChangeRoleRequest request, CancellationToken cancellationToken = default)
    {
        var result = await commands.ChangeRoleAsync(new UserId(userId), request.Role, clock.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, user => Ok(user.ToUserDto()), field: "role");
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
    public async Task<IActionResult> DeactivateUser(Guid userId, CancellationToken cancellationToken = default)
    {
        var result = await commands.DeactivateAsync(new UserId(userId), clock.GetUtcNow(), cancellationToken);
        return result.ToActionResult(HttpContext, user => Ok(user.ToUserDto()));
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
    public async Task<IActionResult> ReactivateUser(Guid userId, CancellationToken cancellationToken = default)
    {
        var result = await commands.ReactivateAsync(new UserId(userId), cancellationToken);
        return result.ToActionResult(HttpContext, user => Ok(user.ToUserDto()));
    }
}
