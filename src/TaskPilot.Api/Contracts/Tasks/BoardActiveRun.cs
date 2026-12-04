using TaskPilot.Domain.Agents.Runs;

namespace TaskPilot.Api.Contracts.Tasks;

/// <summary>
/// The Queued or Running agent run of the task (3.6 R11), null when there is none; a pipeline run also carries its next stage and
/// review cycles for the board chip (C20, C26).
/// </summary>
public sealed record BoardActiveRun(
    Guid Id,
    AgentRunKind Kind,
    AgentRunStatus Status,
    PipelineStage? NextStage,
    [property: System.ComponentModel.DataAnnotations.Range(0, int.MaxValue)] int ReviewCycles);
