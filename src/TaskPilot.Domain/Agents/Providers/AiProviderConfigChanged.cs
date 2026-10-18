using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Agents.Providers;

public sealed record AiProviderConfigChanged(UserId UpdatedBy, DateTimeOffset OccurredAt) : IDomainEvent
{
    public Actor Actor => Actor.Human(UpdatedBy);
}
