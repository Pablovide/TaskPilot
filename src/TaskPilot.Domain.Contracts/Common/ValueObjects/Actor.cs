using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;

namespace TaskPilot.Domain.Common.ValueObjects;

public sealed record Actor
{
    private Actor(ActorKind kind, UserId? userId)
    {
        Kind = kind;
        UserId = userId;
    }

    public ActorKind Kind { get; }

    public UserId? UserId { get; }

    public bool IsHuman => Kind == ActorKind.Human;

    public bool IsAgent => Kind == ActorKind.Agent;

    public static Actor Human(UserId userId)
    {
        if (userId.Value == Guid.Empty)
        {
            throw new ArgumentException("A human actor requires a non-empty user id.", nameof(userId));
        }

        return new Actor(ActorKind.Human, userId);
    }

    public static Actor Agent() => new(ActorKind.Agent, null);

    public static Result<Actor> Create(ActorKind kind, UserId? userId) => kind switch
    {
        ActorKind.Human when userId is null || userId.Value.Value == Guid.Empty =>
            Result.Failure<Actor>(CommonErrors.ActorHumanRequiresUser),
        ActorKind.Human => Result.Success(Human(userId.Value)),
        ActorKind.Agent when userId is not null =>
            Result.Failure<Actor>(CommonErrors.ActorAgentForbidsUser),
        ActorKind.Agent => Result.Success(Agent()),
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, "Unknown actor kind."),
    };
}
