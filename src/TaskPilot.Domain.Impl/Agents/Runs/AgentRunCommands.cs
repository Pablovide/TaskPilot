using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Projects;

namespace TaskPilot.Domain.Agents.Runs;

public sealed class AgentRunCommands(AnalystRunQueuer queuer, AgentRunQueries queries)
{
    public Task<Result<AgentRun>> QueueAnalystAsync(TaskItemId taskId, UserId userId, DateTimeOffset now, CancellationToken ct = default) =>
        queuer.QueueAsync(taskId, userId, now, ct);

    public async Task<Result<AgentRun>> CancelAsync(AgentRunId runId, UserId userId, DateTimeOffset now, CancellationToken ct = default)
    {
        var loaded = await queries.LoadAccessibleAsync(runId, ct);
        if (loaded.IsFailure) return Result.Failure<AgentRun>(loaded.Error);
        var (run, project) = loaded.Value;
        if (project.Archived) return Result.Failure<AgentRun>(ProjectErrors.Archived);
        var canceled = run.RequestCancellation(userId, now);
        if (canceled.IsFailure) return Result.Failure<AgentRun>(AgentErrors.RunNotActive);
        var saved = await queries.SaveRunAsync(run, ct);
        return saved.IsFailure ? Result.Failure<AgentRun>(saved.Error) : Result.Success(run);
    }
}
