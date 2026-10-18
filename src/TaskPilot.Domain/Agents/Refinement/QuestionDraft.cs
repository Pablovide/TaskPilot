using TaskPilot.Domain.Common.Ids;

namespace TaskPilot.Domain.Agents.Refinement;

/// <summary>A question the analyst asks, already posted as a comment on the task.</summary>
public sealed record QuestionDraft(string Text, CommentId QuestionCommentId);
