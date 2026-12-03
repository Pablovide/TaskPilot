using TaskPilot.Api.Contracts.Common;
using TaskPilot.Domain.Agents.Refinement;
using TaskPilot.Domain.Agents.Runs;
using TaskPilot.Domain.Common.ValueObjects;

namespace TaskPilot.Api.Contracts.Agents;

internal static class AgentMappings
{
    public static AgentRunResponse ToResponse(this AgentRun run) => new(
        run.Id.Value, run.TaskItemId.Value, run.Kind, run.Status, run.QueuedAt, run.StartedAt, run.FinishedAt,
        run.FailureReason, run.EscalationKind, run.Attempt, run.TokenBudget, new TokenUsageDto(run.TokenUsage.Input,
            run.TokenUsage.Output, run.TokenUsage.Input + run.TokenUsage.Output), new RunLimitsDto(run.Limits.MaxReviewCycles,
            run.Limits.MaxTestCycles, run.Limits.MaxStageExecutions, run.Limits.MaxAttempts), run.ReviewCycles,
        run.TestCycles, run.TotalStageExecutions, run.NextStage, run.Stages.Select(s => new StageExecutionDto(s.Stage,
            s.Cycle, s.Output, s.Outcome, [], new TokenUsageDto(s.TokenUsage.Input, s.TokenUsage.Output,
            s.TokenUsage.Input + s.TokenUsage.Output), s.At)).ToList(), run.Proposal is not null, run.Model, run.PromptTemplate,
        run.CancellationRequestedAt, run.LastHeartbeatAt);

    public static RefinementRoundDto ToDto(this RefinementRound round) => new(round.Id.Value, round.TaskItemId.Value,
        round.RoundNumber, round.ProposedScore.Value, round.ConfirmedScore?.Value, round.Outcome,
        round.Outcome == RefinementOutcome.Ready, round.CreatedAt, round.EvaluatedAt,
        round.Questions.Select(q => new RefinementQuestionDto(q.Id.Value, q.Text, q.QuestionCommentId.Value,
            q.AnswerCommentId?.Value, q.AnsweredAt)).ToList(), round.Rationale,
        round.EvaluationRationale, round.ProducedByRunId?.Value, round.EvaluatedByRunId?.Value);
}
