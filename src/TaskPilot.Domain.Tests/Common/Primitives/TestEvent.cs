using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Tests.Common.Primitives;

internal sealed record TestEvent(DateTimeOffset OccurredAt) : IDomainEvent;
