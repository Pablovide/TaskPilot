namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>The five fixed columns of a project, in board order.</summary>
public sealed record Board(Guid ProjectId, IReadOnlyList<BoardColumn> Columns, string ProjectName = "", string ProjectKey = "");
