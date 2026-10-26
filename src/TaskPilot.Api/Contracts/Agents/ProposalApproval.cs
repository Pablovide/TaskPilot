using TaskPilot.Api.Contracts.Common;

namespace TaskPilot.Api.Contracts.Agents;

public sealed record ProposalApproval(ActorDto ApprovedBy, DateTimeOffset ApprovedAt);
