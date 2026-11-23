using TaskPilot.Domain.Common.ValueObjects;
using TaskPilot.Domain.Identity.Users;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>The <c>ref</c> shape of activity.md: kind, user id (humans) and a display-name snapshot (humans, when found).</summary>
internal sealed record ActivityActorRef(ActorKind Kind, Guid? UserId, string? Name)
{
    // DECISION: a failed or empty name lookup only omits `name`; a handler never fails because of it (activity.md).
    public static async Task<ActivityActorRef> ResolveAsync(
        IUserRepository users, Actor actor, CancellationToken cancellationToken)
    {
        if (actor.UserId is not { } userId)
        {
            return new ActivityActorRef(actor.Kind, null, null);
        }

        var user = await users.GetByIdAsync(userId, cancellationToken);

        return new ActivityActorRef(actor.Kind, userId.Value, user?.DisplayName.Value);
    }
}
