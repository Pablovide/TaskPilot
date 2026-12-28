using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Messaging;
using TaskPilot.Domain.Common.Primitives;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Projects.Access;
using TaskPilot.Domain.Tasks;

namespace TaskPilot.Domain.Agents.Deliveries;

/// <summary>
/// <c>RetryAgentRunDelivery</c> (C9, ADR 0168): the same delivery, one attempt more. It pushes again when nothing is on the remote
/// and otherwise only does the pull request. Order: 404, then <see cref="AgentDeliveryRules.CheckRetry"/>.
/// </summary>
public sealed class RetryAgentRunDeliveryService(
    ProjectAccessGuard access,
    IAgentRunRepository runs,
    IAgentDeliveryRepository deliveries,
    IPostCommitMessages messages,
    IOptimisticUnitOfWork unitOfWork,
    AgentDeliveryTiming timing)
{
    /// <summary>How many times a retry that lost a write race is checked and applied again (no If-Match, as RetryAgentRun).</summary>
    public const int SaveAttempts = 3;

    public async Task<Result<RetriedDelivery>> RetryAsync(AgentRunId runId, DateTimeOffset now, CancellationToken cancellationToken = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var retried = await ApplyAsync(runId, now, cancellationToken);
            if (retried.IsFailure)
            {
                return retried;
            }

            var saved = await unitOfWork.SaveCheckedAsync(cancellationToken);
            if (saved.IsSuccess)
            {
                return retried;
            }

            // The Worker, the sweep or another retry wrote the row: the checks of the next pass name the reason.
            unitOfWork.DiscardChanges();
            if (saved.Error.Code != ConcurrencyErrors.PreconditionFailed.Code || attempt == SaveAttempts)
            {
                return Result.Failure<RetriedDelivery>(saved.Error);
            }
        }
    }

    private async Task<Result<RetriedDelivery>> ApplyAsync(AgentRunId runId, DateTimeOffset now, CancellationToken ct)
    {
        var run = await runs.GetByIdAsync(runId, ct);
        if (run is null)
        {
            return Result.Failure<RetriedDelivery>(TaskErrors.NotFound);
        }

        var accessible = await access.GetTaskAsync(run.TaskItemId, ct);
        if (accessible.IsFailure)
        {
            return Result.Failure<RetriedDelivery>(accessible.Error);
        }

        var delivery = await deliveries.GetByRunAsync(runId, ct);
        var latest = delivery is null ? null : await deliveries.GetLatestByTaskAsync(run.TaskItemId, ct);
        var hasActiveRun = (await runs.GetActiveByTaskAsync(run.TaskItemId, ct)).Count > 0;
        var allowed = AgentDeliveryRules.CheckRetry(
            accessible.Value.Project, delivery, latest, hasActiveRun, now, timing.StaleAfter);
        if (allowed.IsFailure)
        {
            return Result.Failure<RetriedDelivery>(allowed.Error);
        }

        var retried = delivery!.Retry(now, timing.StaleAfter);
        if (retried.IsFailure)
        {
            return Result.Failure<RetriedDelivery>(retried.Error);
        }

        await deliveries.UpdateAsync(delivery, ct);
        messages.Add(new DeliverAgentRun(delivery.Id, delivery.Attempt));
        return Result.Success(new RetriedDelivery(run, delivery));
    }
}
