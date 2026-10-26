using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Contracts.Common;

/// <summary>Who performs or owns something. <c>UserId</c> is required for Human and forbidden for Agent.</summary>
public sealed record ActorDto(ActorKind Kind, Guid? UserId);
