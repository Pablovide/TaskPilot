using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Queries;

public sealed record ReassignmentReadModel(Guid Id, ActorKind FromKind, Guid? FromId, ActorKind ToKind, Guid? ToId,
    string? ContextNote, string? Instruction, string Branch, ActorKind ByKind, Guid? ById, DateTimeOffset At);
