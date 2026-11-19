namespace TaskPilot.Domain.Identity.Queries;

/// <summary>One team a user belongs to, as GetUser lists it (task 3.2 U5).</summary>
public sealed record UserTeamReadModel(Guid Id, string Name);
