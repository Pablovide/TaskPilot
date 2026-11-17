using TaskPilot.Domain.Identity.Queries;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Api.Contracts.Admin;

public static class UserMappings
{
    public static UserDto ToUserDto(this User user) => new()
    {
        Id = user.Id.Value,
        Email = user.Email.Value,
        DisplayName = user.DisplayName.Value,
        Role = user.Role,
        IsActive = user.IsActive,
        CreatedAt = user.CreatedAt.ToUniversalTime(),
    };

    public static UserDto ToUserDto(this UserReadModel user) => new()
    {
        Id = user.Id,
        Email = user.Email,
        DisplayName = user.DisplayName,
        Role = user.Role,
        IsActive = user.IsActive,
        CreatedAt = user.CreatedAt.ToUniversalTime(),
    };

    public static UserDetailDto ToUserDetailDto(this UserDetailReadModel detail) => new()
    {
        Id = detail.User.Id,
        Email = detail.User.Email,
        DisplayName = detail.User.DisplayName,
        Role = detail.User.Role,
        IsActive = detail.User.IsActive,
        CreatedAt = detail.User.CreatedAt.ToUniversalTime(),
        Teams = detail.Teams.Select(t => new UserTeamDto { Id = t.Id, Name = t.Name }).ToList(),
    };

    public static UserPage ToUserPage(this UserReadPage page) => new()
    {
        Items = page.Items.Select(u => u.ToUserDto()).ToList(),
        NextCursor = page.NextCursor,
    };
}
