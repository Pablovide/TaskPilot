using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;
using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Agents.Deliveries;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.Ids;
using TaskPilot.Domain.Common.Results;
using TaskPilot.Domain.Identity.Auth;
using TaskPilot.Domain.Tasks;
using TaskPilot.Api.Http;
using TaskPilot.Domain.Agents.Llm;
using TaskPilot.Domain.Agents.Retry;
using System.Text.Json;
using TaskPilot.Domain.Agents.Llm.Schemas;

namespace TaskPilot.Api.Controllers.Agents;

[Produces("application/json")]
public sealed class AgentRunsController(AgentRunCommands commands, AgentRunQueries queries, ICurrentUser currentUser,
    TimeProvider clock, RetryAgentRunService retries, AgentDeliveryQueries deliveries, RetryAgentRunDeliveryService deliveryRetries) : ApiControllerBase
{
    /// <summary>Trigger the analyst for a task.</summary>
    /// <remarks>
    /// moscow: must; command: AgentRun.Queue; authz: ProjectAccess.
    /// Response headers: Location (queued run), Retry-After (seconds).
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/analyst-runs", Name = "QueueAnalystRun")]
    [ProducesResponseType<AgentRunResponse>(StatusCodes.Status202Accepted)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> QueueAnalystRun(
        Guid taskId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] QueueAnalystRunRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        // A number outside the enum binds, so it is refused here like an unknown name.
        var mode = request?.Mode ?? AnalystRunMode.Normal;
        if (!Enum.IsDefined(mode))
        {
            ModelState.AddModelError("mode", "Mode must be normal or retry.");
            return ValidationProblemFactory.Create(ControllerContext);
        }

        var result = await commands.QueueAnalystAsync(
            TaskItemId.From(taskId), currentUser.UserId,
            mode == AnalystRunMode.Retry ? AgentRunTrigger.Retry : AgentRunTrigger.Normal,
            clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        Response.Headers.Location = $"/api/v1/agent-runs/{result.Value.Id.Value}";
        Response.Headers.RetryAfter = "2";
        return Accepted(Response.Headers.Location.ToString(), result.Value.ToResponse());
    }

    /// <summary>List the agent runs of a task, newest first.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/agent-runs", Name = "ListTaskAgentRuns")]
    [ProducesResponseType<CursorPage<AgentRunResponse>>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> ListTaskAgentRuns(
        Guid taskId,
        [FromQuery, Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null,
        [FromQuery] AgentRunStatus? status = null)
    {
        var result = await queries.ListAsync(TaskItemId.From(taskId), limit, cursor, status, HttpContext.RequestAborted);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        var byRun = await deliveries.GetForTaskAsync(TaskItemId.From(taskId), HttpContext.RequestAborted);
        return Ok(new CursorPage<AgentRunResponse>(
            result.Value.Items.Select(x => x.ToResponse(delivery: byRun.GetValueOrDefault(x.Id))).ToList(), result.Value.NextCursor));
    }

    /// <summary>Get an agent run (polling target).</summary>
    /// <remarks>
    /// moscow: must; command: query; authz: ProjectAccess.
    /// Response headers: Retry-After (seconds, only while the run is Queued or Running).
    /// </remarks>
    [HttpGet("agent-runs/{runId:guid}", Name = "GetAgentRun")]
    [ProducesResponseType<AgentRunResponse>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetAgentRun(Guid runId, CancellationToken cancellationToken)
    {
        var result = await queries.GetAsync(AgentRunId.From(runId), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        if (result.Value.Status is AgentRunStatus.Queued or AgentRunStatus.Running) Response.Headers.RetryAfter = "2";
        var delivery = await deliveries.GetForRunAsync(result.Value, cancellationToken);
        return Ok(result.Value.ToResponse(includeStageDetails: true, delivery));
    }

    /// <summary>Cancel an agent run cooperatively.</summary>
    /// <remarks>
    /// moscow: must; command: AgentRun.Cancel; authz: ProjectAccess.
    /// Response headers: Location (the run), Retry-After (seconds).
    /// </remarks>
    [HttpPost("agent-runs/{runId:guid}/cancellation", Name = "CancelAgentRun")]
    [ProducesResponseType<AgentRunResponse>(StatusCodes.Status202Accepted)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> CancelAgentRun(Guid runId, CancellationToken cancellationToken)
    {
        var result = await commands.CancelAsync(AgentRunId.From(runId), currentUser.UserId, clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        Response.Headers.Location = $"/api/v1/agent-runs/{runId}";
        Response.Headers.RetryAfter = "2";
        return Accepted(Response.Headers.Location.ToString(), result.Value.ToResponse());
    }

    /// <summary>Retry a finished pipeline run with a fresh run.</summary>
    /// <remarks>
    /// moscow: must; command: AgentRun.Queue; authz: ProjectAccess.
    /// Response headers: Location (the new run), Retry-After (seconds).
    /// </remarks>
    [HttpPost("agent-runs/{runId:guid}/retry", Name = "RetryAgentRun")]
    [ProducesResponseType<AgentRunResponse>(StatusCodes.Status202Accepted)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RetryAgentRun(
        Guid runId,
        [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RetryAgentRunRequest? request = null,
        CancellationToken cancellationToken = default)
    {
        var result = await retries.RetryAsync(
            AgentRunId.From(runId), request?.AdditionalInstruction, currentUser.UserId, clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        Response.Headers.Location = $"/api/v1/agent-runs/{result.Value.Id.Value}";
        Response.Headers.RetryAfter = "2";
        return Accepted(Response.Headers.Location.ToString(), result.Value.ToResponse());
    }

    /// <summary>Get the change proposal of a pipeline run.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("agent-runs/{runId:guid}/proposal", Name = "GetAgentRunProposal")]
    [ProducesResponseType<ChangeProposalDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> GetAgentRunProposal(Guid runId, CancellationToken cancellationToken)
    {
        var result = await queries.GetProposalAsync(AgentRunId.From(runId), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        var (run, _) = result.Value;
        var proposal = run.Proposal!;
        var planner = run.Stages.LastOrDefault(s => s.Stage == PipelineStage.Planner);
        var steps = planner is null ? [] : JsonSerializer.Deserialize<PlannerOutput>(planner.Output, JsonOptions)?.Steps ?? [];
        var edits = JsonSerializer.Deserialize<IReadOnlyList<ProposedEdit>>(proposal.EditsJson, JsonOptions) ?? [];
        var counts = DiffCounts(proposal.Patch);
        var files = edits.GroupBy(e => e.Path, StringComparer.Ordinal).Select(g =>
            new ProposalFileDto(g.Key, g.Last().Kind, counts.GetValueOrDefault(g.Key).Added, counts.GetValueOrDefault(g.Key).Removed)).ToList();
        return Ok(new ChangeProposalDto(run.Id.Value, proposal.Plan, proposal.DesignNotes, steps, files, proposal.Patch, proposal.BaseCommit,
            proposal.Branch.Value, proposal.TestSummary, proposal.CreatedAt));
    }

    /// <summary>Download the proposal of a pipeline run as a patch file.</summary>
    /// <remarks>
    /// moscow: must; command: query; authz: ProjectAccess.
    /// Response headers: Content-Disposition (attachment; filename="TP-&lt;n&gt;-run-&lt;short id&gt;.diff"), X-Content-Type-Options.
    /// </remarks>
    [HttpGet("agent-runs/{runId:guid}/proposal/patch", Name = "DownloadAgentRunProposalPatch")]
    [Produces("text/x-diff; charset=utf-8")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> DownloadAgentRunProposalPatch(Guid runId, CancellationToken cancellationToken)
    {
        var result = await queries.GetProposalAsync(AgentRunId.From(runId), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        var (run, taskKey) = result.Value;
        Response.Headers.ContentDisposition = ContentDispositionHeader.Attachment($"{taskKey}-run-{run.Id.Value.ToString("N")[..8]}.diff");
        Response.Headers.XContentTypeOptions = "nosniff";
        return File(new System.Text.UTF8Encoding(false).GetBytes(run.Proposal!.Patch), "text/x-diff; charset=utf-8");
    }

    /// <summary>Retry the delivery of a run to the repository.</summary>
    /// <remarks>
    /// moscow: must; command: AgentDelivery.Retry; authz: ProjectAccess.
    /// Response headers: Location (the run), Retry-After (seconds).
    /// </remarks>
    [HttpPost("agent-runs/{runId:guid}/delivery/retry", Name = "RetryAgentRunDelivery")]
    [ProducesResponseType<AgentRunResponse>(StatusCodes.Status202Accepted)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> RetryAgentRunDelivery(Guid runId, CancellationToken cancellationToken)
    {
        var result = await deliveryRetries.RetryAsync(AgentRunId.From(runId), clock.GetUtcNow(), cancellationToken);
        if (result.IsFailure) return result.Error.ToProblem(HttpContext);
        Response.Headers.Location = $"/api/v1/agent-runs/{runId}";
        Response.Headers.RetryAfter = "2";
        return Accepted(Response.Headers.Location.ToString(), result.Value.Run.ToResponse(delivery: result.Value.Delivery));
    }

    private static JsonSerializerOptions JsonOptions => LlmJson.Options;

    private static Dictionary<string, (int Added, int Removed)> DiffCounts(string patch)
    {
        var result = new Dictionary<string, (int Added, int Removed)>(StringComparer.Ordinal);
        string? path = null;
        foreach (var line in patch.Split('\n'))
        {
            if (line.StartsWith("+++ b/", StringComparison.Ordinal)) { path = line[6..].TrimEnd('\r'); result.TryAdd(path, (0, 0)); }
            else if (path is not null && line.Length > 0 && line[0] == '+' && !line.StartsWith("+++", StringComparison.Ordinal))
                result[path] = (result[path].Added + 1, result[path].Removed);
            else if (path is not null && line.Length > 0 && line[0] == '-' && !line.StartsWith("---", StringComparison.Ordinal))
                result[path] = (result[path].Added, result[path].Removed + 1);
        }
        return result;
    }
}
