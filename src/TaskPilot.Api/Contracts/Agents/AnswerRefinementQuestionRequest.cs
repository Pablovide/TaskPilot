using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record AnswerRefinementQuestionRequest
{
    /// <summary>Text of the answer; stored as a human comment on the task.</summary>
    [StringLength(int.MaxValue, MinimumLength = 1)]
    public required string Body { get; init; }
}
