using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed class Comment : Entity<CommentId>
{
    private Comment()
    {
        Author = null!;
        Body = null!;
    }

    private Comment(CommentId id, Actor author, string body, DateTimeOffset createdAt, CommentId? replyTo)
        : base(id)
    {
        Author = author;
        Body = body;
        CreatedAt = createdAt;
        ReplyTo = replyTo;
    }

    public Actor Author { get; private set; }

    public string Body { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset? EditedAt { get; private set; }

    public CommentId? ReplyTo { get; private set; }

    internal static Comment Create(Actor author, string body, DateTimeOffset createdAt, CommentId? replyTo) =>
        new(CommentId.New(), author, body, createdAt, replyTo);

    internal void Edit(string body, DateTimeOffset editedAt)
    {
        Body = body;
        EditedAt = editedAt;
    }
}
