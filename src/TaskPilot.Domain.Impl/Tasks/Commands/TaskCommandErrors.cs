using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>Errors only the task commands produce.</summary>
public static class TaskCommandErrors
{
    /// <summary>Detail text of the 501 problem.</summary>
    public const string AgentHandOverDetail = "Agent hand-over arrives with task 3.7";

    // DECISION: the 501 for agent hand-over (K7) is a failure the Api recognises by reference and answers as 501 problem+json
    // with AgentHandOverDetail; ErrorType has no NotImplemented value and WS0 owns ResultExtensions.
    public static readonly DomainError AgentHandOverNotImplemented = DomainError.Failure(
        "Common.NotImplemented", AgentHandOverDetail);

    public static readonly DomainError EmptyPatch = DomainError.Validation(
        "Validation.Failed", "At least one of title, description or position is required.");
}
