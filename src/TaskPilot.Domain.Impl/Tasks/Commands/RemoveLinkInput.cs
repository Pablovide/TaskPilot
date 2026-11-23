namespace TaskPilot.Domain.Tasks.Commands;

public sealed record RemoveLinkInput(Guid TaskId, Guid LinkId, long ExpectedVersion);
