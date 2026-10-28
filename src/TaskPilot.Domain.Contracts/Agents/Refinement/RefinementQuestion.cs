using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Agents.Refinement;

public sealed class RefinementQuestion : Entity<RefinementQuestionId>
{
    private RefinementQuestion()
    {
        Text = string.Empty;
    }

    private RefinementQuestion(string text, CommentId questionCommentId)
        : base(RefinementQuestionId.New())
    {
        Text = text;
        QuestionCommentId = questionCommentId;
    }

    public string Text { get; private set; }

    public CommentId QuestionCommentId { get; private set; }

    public CommentId? AnswerCommentId { get; private set; }

    public DateTimeOffset? AnsweredAt { get; private set; }

    public bool IsAnswered => AnswerCommentId is not null;

    internal static RefinementQuestion Create(string text, CommentId questionCommentId) =>
        new(text, questionCommentId);

    internal void Answer(CommentId answerCommentId, DateTimeOffset now)
    {
        AnswerCommentId = answerCommentId;
        AnsweredAt = now;
    }
}
