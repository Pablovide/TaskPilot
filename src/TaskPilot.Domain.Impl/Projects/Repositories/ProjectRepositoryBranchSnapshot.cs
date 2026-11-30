namespace TaskPilot.Domain.Projects.Repositories;

public sealed record ProjectRepositoryBranchSnapshot(string Name, string HeadCommit, DateTimeOffset LastCommitAt, bool IsDefault);
