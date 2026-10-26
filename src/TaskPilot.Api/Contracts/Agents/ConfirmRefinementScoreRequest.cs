using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record ConfirmRefinementScoreRequest
{
    /// <summary>One of 1, 2, 3, 5, 8, 13.</summary>
    [Range(1, 13)]
    public required int Score { get; init; }
}
