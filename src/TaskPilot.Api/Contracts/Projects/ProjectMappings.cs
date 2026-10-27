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
}
