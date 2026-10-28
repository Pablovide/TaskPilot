using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.TaskItems;

public sealed class Reassignment : Entity<ReassignmentId>
{
    private Reassignment()
    {
        From = null!;
        To = null!;
        ContextNote = null!;
        Branch = null!;
        By = null!;
    }

    private Reassignment(
        ReassignmentId id,
        Actor from,
        Actor to,
        string contextNote,
        string? instruction,
        BranchName branch,
        Actor by,
        DateTimeOffset at)
        : base(id)
    {
        From = from;
        To = to;
        ContextNote = contextNote;
        Instruction = instruction;
        Branch = branch;
        By = by;
        At = at;
    }

    // Never null: a first assignment is not recorded as a reassignment.
    public Actor From { get; private set; }

    public Actor To { get; private set; }

    public string ContextNote { get; private set; }

    public string? Instruction { get; private set; }

    public BranchName Branch { get; private set; }

    public Actor By { get; private set; }

    public DateTimeOffset At { get; private set; }

    internal static Reassignment Create(
        Actor from,
        Actor to,
        string contextNote,
        string? instruction,
        BranchName branch,
        Actor by,
        DateTimeOffset at) =>
        new(ReassignmentId.New(), from, to, contextNote, instruction, branch, by, at);
}
