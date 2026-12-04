using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Tasks;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>The request field a task validation error belongs to, so a 400 carries <c>errors[field]</c> (conventions 2.1).</summary>
internal static class TaskErrorFields
{
    public static string? For(DomainError error) => error.Code switch
    {
        "Tasks.TitleRequired" or "Tasks.TitleTooLong" => "title",
        "Tasks.DescriptionTooLong" => "description",
        "Common.ScoreInvalid" or "Tasks.ScoreRequired" or "Tasks.ScoreNotAllowed" => "score",
        "Tasks.AssigneeNotAccessible" => "assignee",
        "Common.BranchNameInvalid" or "Tasks.WorkingBranchRequired" => "workingBranch",
        "Tasks.ContextNoteRequired" => "contextNote",
        "Tasks.InstructionRequired" => "instruction",
        "Tasks.BlockReasonRequired" => "reason",
        "Tasks.RoundMismatch" => "refinementRoundId",
        // An empty merge patch is about the whole body (the same key ValidationProblemFactory uses), so the 400 still has errors.
        "Validation.Failed" => "body",
        _ => null,
    };
}
