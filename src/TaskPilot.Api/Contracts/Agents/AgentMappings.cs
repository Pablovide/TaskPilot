using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Contracts.Agents;

internal static class AgentMappings
{
    // DECISION (WS0): stage details stay null here; GetAgentRun fills them from the stage output JSON (WS3, C20).
    public static AgentRunResponse ToResponse(this AgentRun run) => new(
        run.Id.Value, run.TaskItemId.Value, run.Kind, run.Status, run.QueuedAt, run.StartedAt, run.FinishedAt,
        run.FailureReason, run.EscalationKind, run.Attempt, run.TokenBudget, new TokenUsageDto(run.TokenUsage.Input,
            run.TokenUsage.Output, run.TokenUsage.Input + run.TokenUsage.Output), new RunLimitsDto(run.Limits.MaxReviewCycles,
            run.Limits.MaxTestCycles, run.Limits.MaxStageExecutions, run.Limits.MaxAttempts),
        run.Kind == AgentRunKind.Pipeline ? run.Limits.Profile : null, run.ReviewCycles,
        run.TestCycles, run.TotalStageExecutions, run.NextStage, run.BaseCommit, run.Branch?.Value,
        run.Stages.Select(s => new AgentRunStageDto(s.Stage, s.Cycle, s.Outcome, ToKinds(s.Findings),
            new TokenUsageDto(s.TokenUsage.Input, s.TokenUsage.Output, s.TokenUsage.Input + s.TokenUsage.Output), s.At,
            s.PromptTemplate, null)).ToList(), run.Proposal is not null, run.Model, run.PromptTemplate,
        run.CancellationRequestedAt, run.LastHeartbeatAt);

    /// <summary>The set flags of <paramref name="findings"/> as the contract's array, in declaration order; None is empty.</summary>
    public static IReadOnlyList<ReviewFindingKind> ToKinds(ReviewFindingKinds findings)
    {
        var kinds = new List<ReviewFindingKind>();
        if (findings.HasFlag(ReviewFindingKinds.Design)) kinds.Add(ReviewFindingKind.Design);
        if (findings.HasFlag(ReviewFindingKinds.Pattern)) kinds.Add(ReviewFindingKind.Pattern);
        if (findings.HasFlag(ReviewFindingKinds.Other)) kinds.Add(ReviewFindingKind.Other);
        return kinds;
    }

    public static RefinementRoundDto ToDto(this RefinementRound round) => new(round.Id.Value, round.TaskItemId.Value,
        round.RoundNumber, round.ProposedScore.Value, round.ConfirmedScore?.Value, round.Outcome,
        round.Outcome == RefinementOutcome.Ready, round.CreatedAt, round.EvaluatedAt,
        round.Questions.Select(q => new RefinementQuestionDto(q.Id.Value, q.Text, q.QuestionCommentId.Value,
            q.AnswerCommentId?.Value, q.AnsweredAt)).ToList(), round.Rationale,
        round.EvaluationRationale, round.ProducedByRunId?.Value, round.EvaluatedByRunId?.Value);
}
