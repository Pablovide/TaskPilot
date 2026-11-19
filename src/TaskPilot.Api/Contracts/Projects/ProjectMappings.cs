using TaskPilot.Domain.Identity.Teams.Queries;
using TaskPilot.Domain.Projects.Queries;

namespace TaskPilot.Api.Contracts.Projects;

public static class ProjectMappings
{
    public static ProjectDto ToProjectDto(this ProjectReadModel project) => new()
    {
        Id = project.Id,
        Name = project.Name,
        Key = project.Key,
        Description = project.Description,
        CreatedAt = project.CreatedAt,
        Archived = project.Archived,
        HasRepository = project.HasRepository,
        Role = project.Role,
        MemberCount = project.MemberCount,
        OpenTaskCount = project.OpenTaskCount,
        TotalTaskCount = project.TotalTaskCount,
        LastActivityAt = project.LastActivityAt,
    };

    public static ProjectAccessDto ToProjectAccessDto(this ProjectAccessReadModel access) => new()
    {
        TeamId = access.TeamId,
        GrantedBy = access.GrantedBy,
        GrantedAt = access.GrantedAt,
    };

    public static ProjectMember ToProjectMember(this ProjectMemberReadModel member) => new()
    {
        Id = member.Id,
        DisplayName = member.DisplayName,
        IsActive = member.IsActive,
    };

    public static TeamDto ToTeamDto(this TeamReadModel team) => new()
    {
        Id = team.Id,
        Name = team.Name,
        Members = team.Members.Select(m => m.ToTeamMemberDto()).ToList(),
    };

    public static TeamMemberDto ToTeamMemberDto(this TeamMemberReadModel member) => new()
    {
        UserId = member.UserId,
        JoinedAt = member.JoinedAt,
    };
}
