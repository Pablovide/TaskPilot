using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>Errors only the task commands produce.</summary>
public static class TaskCommandErrors
{
    public static readonly DomainError EmptyPatch = DomainError.Validation(
        "Validation.Failed", "At least one of title, description or position is required.");
}
