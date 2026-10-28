using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed class Checkpoint : Entity<CheckpointId>
{
    private Checkpoint()
    {
        Note = null!;
        Author = null!;
    }

    private Checkpoint(CheckpointId id, CheckpointKind kind, string note, Actor author, DateTimeOffset at)
        : base(id)
    {
        Kind = kind;
        Note = note;
        Author = author;
        At = at;
    }

    public CheckpointKind Kind { get; private set; }

    public string Note { get; private set; }

    public Actor Author { get; private set; }

    public DateTimeOffset At { get; private set; }

    internal static Checkpoint Create(CheckpointKind kind, string note, Actor author, DateTimeOffset at) =>
        new(CheckpointId.New(), kind, note, author, at);
}
