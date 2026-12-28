using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Domain.Tasks.Activity;

/// <summary>
/// AgentDeliveryStatusChanged to one entry per final state of an attempt (G7): Delivered writes <c>AgentChangesDelivered</c>; a
/// failure code (Conflict, Failed, or Pushed without its pull request) writes <c>AgentDeliveryFailed</c>. The creation, a retry and
/// the push itself write nothing.
/// </summary>
public sealed class AgentDeliveryActivityHandler(IActivityEntryRepository activity, IAgentDeliveryRepository deliveries)
    : IDomainEventHandler<AgentDeliveryStatusChanged>
{
    public async Task<Result> HandleAsync(AgentDeliveryStatusChanged domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        if (domainEvent.FailureCode is { } failure)
        {
            return await ActivityEntryWriter.AddAsync(
                activity, domainEvent.TaskItemId, Actor.Agent(), ActivityType.AgentDeliveryFailed,
                AgentRunActivityData.DeliveryFailed(domainEvent.RunId, domainEvent.To, failure), domainEvent.OccurredAt, cancellationToken);
        }

        if (domainEvent.To != AgentDeliveryStatus.Delivered
            || await deliveries.GetByIdAsync(domainEvent.DeliveryId, cancellationToken) is not { CommitSha: { } commit } delivery)
        {
            return Result.Success();
        }

        // PullRequestReference already allows https only; the timeline is a second place where a link is shown, so it checks as well.
        var url = delivery.PullRequestUrl is { } address && address.Scheme == Uri.UriSchemeHttps ? address : null;
        return await ActivityEntryWriter.AddAsync(
            activity, domainEvent.TaskItemId, Actor.Agent(), ActivityType.AgentChangesDelivered,
            AgentRunActivityData.Delivered(domainEvent.RunId, delivery.Branch, commit, delivery.PullRequestNumber, url),
            domainEvent.OccurredAt, cancellationToken);
    }
}
