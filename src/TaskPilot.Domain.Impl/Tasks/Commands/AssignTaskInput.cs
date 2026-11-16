using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>AssignTask input (K7): the assignee actor plus the reassignment details.</summary>
public sealed record AssignTaskInput(Actor Assignee, string? ContextNote, string? WorkingBranch);
