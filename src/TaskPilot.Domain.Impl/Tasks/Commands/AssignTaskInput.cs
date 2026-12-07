using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>
/// AssignTask input (K7): the assignee actor plus the reassignment details. <paramref name="Instruction"/> is what the agent must do
/// (mandatory for a hand-over to the agent, P3/C12); human paths ignore it.
/// </summary>
public sealed record AssignTaskInput(Actor Assignee, string? ContextNote, string? WorkingBranch, string? Instruction = null);
