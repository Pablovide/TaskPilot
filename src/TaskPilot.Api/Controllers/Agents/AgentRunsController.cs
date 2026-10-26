using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Mvc;
using TaskPilot.Api.Contracts.Agents;
using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api.Controllers.Agents;

[Produces("application/json")]
public sealed class AgentRunsController : ApiControllerBase
{
    /// <summary>Trigger the analyst for a task.</summary>
    /// <remarks>
    /// moscow: must; command: AgentRun.Queue; authz: ProjectAccess.
    /// Response headers: Location (queued run), Retry-After (seconds).
    /// </remarks>
    [HttpPost("tasks/{taskId:guid}/analyst-runs", Name = "QueueAnalystRun")]
    [ProducesResponseType<AgentRunResponse>(StatusCodes.Status202Accepted)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<AgentRunResponse> QueueAnalystRun(Guid taskId)
    {
        return NotImplementedYet();
    }

    /// <summary>List the agent runs of a task, newest first.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("tasks/{taskId:guid}/agent-runs", Name = "ListTaskAgentRuns")]
    [ProducesResponseType<CursorPage<AgentRunResponse>>(StatusCodes.Status200OK)]
    [ValidationProblemResponse]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<CursorPage<AgentRunResponse>> ListTaskAgentRuns(
        Guid taskId,
        [FromQuery, Range(1, 200)] int limit = 50,
        [FromQuery] string? cursor = null,
        [FromQuery] AgentRunStatus? status = null)
    {
        return NotImplementedYet();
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
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<AgentRunResponse> GetAgentRun(Guid runId)
    {
        return NotImplementedYet();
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
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<AgentRunResponse> CancelAgentRun(Guid runId)
    {
        return NotImplementedYet();
    }

    /// <summary>Get the change proposal of a pipeline run.</summary>
    /// <remarks>moscow: must; command: query; authz: ProjectAccess</remarks>
    [HttpGet("agent-runs/{runId:guid}/proposal", Name = "GetAgentRunProposal")]
    [ProducesResponseType<ChangeProposalDto>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<ChangeProposalDto> GetAgentRunProposal(Guid runId)
    {
        return NotImplementedYet();
    }

    /// <summary>Explicitly approve the change proposal of a run.</summary>
    /// <remarks>moscow: could; command: AgentRun.ApproveProposal (requested); authz: ProjectAccess</remarks>
    [HttpPost("agent-runs/{runId:guid}/proposal/approval", Name = "ApproveAgentRunProposal")]
    [ProducesResponseType<ProposalApproval>(StatusCodes.Status200OK)]
    [ProblemResponse(StatusCodes.Status401Unauthorized)]
    [ProblemResponse(StatusCodes.Status404NotFound)]
    [ProblemResponse(StatusCodes.Status409Conflict)]
    [ProblemResponse(StatusCodes.Status429TooManyRequests)]
    [ProblemResponse(StatusCodes.Status501NotImplemented)]
    public ActionResult<ProposalApproval> ApproveAgentRunProposal(Guid runId)
    {
        return NotImplementedYet();
    }
}
