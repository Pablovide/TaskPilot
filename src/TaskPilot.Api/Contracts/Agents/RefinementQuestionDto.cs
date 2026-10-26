using System.ComponentModel.DataAnnotations;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record RefinementQuestionDto(
    Guid Id,
    [property: StringLength(2000)] string Text,
    Guid QuestionCommentId,
    Guid? AnswerCommentId,
    DateTimeOffset? AnsweredAt);
