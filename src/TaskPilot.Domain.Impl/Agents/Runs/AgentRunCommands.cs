using TaskPilot.Domain.Common;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Projects;

namespace TaskPilot.Domain.Agents.Runs;

public sealed class AgentRunCommands(AnalystRunQueuer queuer, AgentRunQueries queries)
{
    public Task<Result<AgentRun>> QueueAnalystAsync(TaskItemId taskId, UserId userId, DateTimeOffset now, CancellationToken ct = default) =>
        queuer.QueueAsync(taskId, userId, now, ct);

    public Task<Result<AgentRun>> QueueAnalystAsync(TaskItemId taskId, UserId userId, AgentRunTrigger mode, DateTimeOffset now,
        CancellationToken ct = default) =>
        queuer.QueueAsync(taskId, userId, mode, now, ct);

    /// <summary>How many times a cancellation that lost a race with the Worker's own write (Start, heartbeat, stage) is re-read and re-applied.</summary>
    public const int CancelAttempts = 3;

    // DECISION (3.8 WS5b D3): CancelAgentRun takes no If-Match, so a PreconditionFailed at the save only means the Worker wrote the
    // row meanwhile (Start, a heartbeat or a stage). The request is re-read and re-applied a bounded number of times instead of
    // answering 412; RequestCancellation is idempotent, so a repeat is harmless.
    public async Task<Result<AgentRun>> CancelAsync(AgentRunId runId, UserId userId, DateTimeOffset now, CancellationToken ct = default)
    {
        for (var attempt = 1; ; attempt++)
        {
            var loaded = await queries.LoadAccessibleAsync(runId, ct);
            if (loaded.IsFailure) return Result.Failure<AgentRun>(loaded.Error);
            var (run, project) = loaded.Value;
            if (project.Archived) return Result.Failure<AgentRun>(ProjectErrors.Archived);
            var canceled = run.RequestCancellation(userId, now);
            if (canceled.IsFailure) return Result.Failure<AgentRun>(AgentErrors.RunNotActive);
            var saved = await queries.SaveRunAsync(run, ct);
            if (saved.IsSuccess) return Result.Success(run);
            if (saved.Error.Code != ConcurrencyErrors.PreconditionFailed.Code || attempt == CancelAttempts)
            {
                return Result.Failure<AgentRun>(saved.Error);
            }

            queries.DiscardChanges();
        }
    }
}
