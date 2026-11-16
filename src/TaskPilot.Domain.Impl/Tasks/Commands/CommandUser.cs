using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Commands;

/// <summary>The current user as the task command services receive it (A5, A8): the Api builds it from <c>ICurrentUser</c>.</summary>
public sealed record CommandUser(UserId UserId, bool IsAdmin)
{
    // DECISION (A8): admins act as humans like members; the actor of every command is a human actor.
    public Actor Actor => Actor.Human(UserId);
}
