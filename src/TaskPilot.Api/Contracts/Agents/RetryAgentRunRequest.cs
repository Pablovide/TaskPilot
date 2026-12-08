using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Agents;

/// <summary>Optional body of RetryAgentRun.</summary>
public sealed record RetryAgentRunRequest
{
    [StringLength(4000)]
    public string? AdditionalInstruction { get; init; }
}
