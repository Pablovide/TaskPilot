using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>Recorded hand-over between two assignees.</summary>
public sealed record ReassignmentDto(
    Guid Id,
    ActorDto From,
    ActorDto To,
    string? ContextNote,
    string? Instruction,
    string Branch,
    ActorDto By,
    DateTimeOffset At);
