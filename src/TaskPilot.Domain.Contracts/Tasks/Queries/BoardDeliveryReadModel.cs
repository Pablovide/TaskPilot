namespace TaskPilot.Domain.Tasks.Queries;

/// <summary>
/// The last delivery of a task (ADR 0164). The status is the name of an <c>AgentDeliveryStatus</c>: the Tasks module does not
/// reference the Agents module, as in <see cref="BoardActiveRunReadModel"/>.
/// </summary>
public sealed record BoardDeliveryReadModel(string Status, int? PullRequestNumber, Uri? PullRequestUrl);
