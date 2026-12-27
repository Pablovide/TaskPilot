using Microsoft.Extensions.DependencyInjection;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// Recovers deliveries whose message or worker was lost (C7, ADR 0168): an open delivery that has not changed for
/// <see cref="AgentDeliveryTiming.StaleAfter"/> starts its next attempt with a new message, or stops as Interrupted after three in a
/// row. Each delivery has its own scope and unit of work and is checked again there, so a second sweep changes nothing.
/// </summary>
public sealed class AgentDeliverySweep(IServiceScopeFactory scopes, IAgentDeliveryRepository deliveries, AgentDeliveryTiming timing)
{
    /// <summary>Most deliveries handled per sweep; the next sweep takes the rest (oldest first).</summary>
    public const int BatchSize = 100;

    public async Task<AgentDeliverySweepResult> SweepAsync(Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(now);

        var ids = (await deliveries.GetStaleAsync(now() - timing.StaleAfter, BatchSize, cancellationToken)).Select(d => d.Id).ToList();
        int restarted = 0, stopped = 0, skipped = 0, errors = 0;
        foreach (var id in ids)
        {
            try
            {
                switch (await SweepOneAsync(id, now, cancellationToken))
                {
                    case true: restarted++; break;
                    case false: stopped++; break;
                    default: skipped++; break;
                }
            }
            catch (Exception) when (!cancellationToken.IsCancellationRequested)
            {
                // One broken delivery must not stop the others; the next sweep tries it again.
                errors++;
            }
        }

        return new AgentDeliverySweepResult(ids.Count, restarted, stopped, skipped, errors);
    }

    /// <summary>True when the next attempt was sent, false when the delivery stopped, null when there was nothing to do.</summary>
    private async Task<bool?> SweepOneAsync(AgentDeliveryId id, Func<DateTimeOffset> now, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var repository = scope.ServiceProvider.GetRequiredService<IAgentDeliveryRepository>();
        var unitOfWork = scope.ServiceProvider.GetRequiredService<IOptimisticUnitOfWork>();

        var delivery = await repository.GetByIdAsync(id, cancellationToken);
        var at = now();
        if (delivery is null || !delivery.IsStale(at, timing.StaleAfter) || delivery.Interrupt(at).IsFailure)
        {
            return null;
        }

        if (delivery.IsOpen)
        {
            scope.ServiceProvider.GetRequiredService<IPostCommitMessages>().Add(new DeliverAgentRun(delivery.Id, delivery.Attempt));
        }

        await repository.UpdateAsync(delivery, cancellationToken);

        // A lost save means that a worker or a person wrote the delivery meanwhile: it is not stale any more.
        return (await unitOfWork.SaveCheckedAsync(cancellationToken)).IsSuccess ? delivery.IsOpen : null;
    }
}
