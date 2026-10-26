# WS4 report: Agents controllers

## Summary

All 14 operations of `docs/api/modules/agents.yaml` are exposed as controller actions that return `NotImplementedYet()`.
`dotnet build TaskPilot.slnx -c Release` gives 0 warnings and 0 errors; `dotnet test` stays at 854 passed.
The single run resource is `AgentRunResponse` in `TaskPilot.Api.Contracts.Agents`; the 202 `RunAccepted` actions use it.

## Files

- `src/TaskPilot.Api/Controllers/Agents/`: `RefinementRoundsController.cs`, `AgentRunsController.cs`, `TaskMemoryController.cs`.
- `src/TaskPilot.Api/Contracts/Agents/` (one type per file): `AgentRunResponse`, `RunLimitsDto`, `StageExecutionDto`,
  `ReviewFindingKind` (enum), `RefinementRoundDto`, `RefinementQuestionDto`, `RefinementRoundList`,
  `AnswerRefinementQuestionRequest`, `ConfirmRefinementScoreRequest`, `ChangeProposalDto`, `ReviewerFinding`,
  `ProposalApproval`, `CheckpointDto`, `CheckpointList`, `AddCheckpointRequest`, `TaskSummaryDto`, `TaskSummaryList`,
  `AddTaskSummaryRequest`.

## Operations (14)

| operationId | Method | Path (under /api/v1) | controller.action |
|---|---|---|---|
| ListRefinementRounds | GET | /tasks/{taskId}/refinement-rounds | RefinementRoundsController.ListRefinementRounds |
| GetRefinementRound | GET | /refinement-rounds/{roundId} | RefinementRoundsController.GetRefinementRound |
| AnswerRefinementQuestion | POST | /refinement-rounds/{roundId}/questions/{questionId}/answer | RefinementRoundsController.AnswerRefinementQuestion |
| ConfirmRefinementScore | PUT | /refinement-rounds/{roundId}/confirmed-score | RefinementRoundsController.ConfirmRefinementScore |
| QueueAnalystRun | POST | /tasks/{taskId}/analyst-runs | AgentRunsController.QueueAnalystRun |
| ListTaskAgentRuns | GET | /tasks/{taskId}/agent-runs | AgentRunsController.ListTaskAgentRuns |
| GetAgentRun | GET | /agent-runs/{runId} | AgentRunsController.GetAgentRun |
| CancelAgentRun | POST | /agent-runs/{runId}/cancellation | AgentRunsController.CancelAgentRun |
| GetAgentRunProposal | GET | /agent-runs/{runId}/proposal | AgentRunsController.GetAgentRunProposal |
| ApproveAgentRunProposal | POST | /agent-runs/{runId}/proposal/approval | AgentRunsController.ApproveAgentRunProposal |
| ListTaskCheckpoints | GET | /tasks/{taskId}/checkpoints | TaskMemoryController.ListTaskCheckpoints |
| AddTaskCheckpoint | POST | /tasks/{taskId}/checkpoints | TaskMemoryController.AddTaskCheckpoint |
| ListTaskSummaries | GET | /tasks/{taskId}/summaries | TaskMemoryController.ListTaskSummaries |
| AddTaskSummary | POST | /tasks/{taskId}/summaries | TaskMemoryController.AddTaskSummary |

## Deviations from the contract and why

- Scores (`proposedScore`, `confirmedScore`, request `score`) are `int` with `[Range(1, 13)]`, not the Domain `Score` struct: the struct
  does not serialize as a bare integer. `[Range]` cannot express the exact set 1, 2, 3, 5, 8, 13; the domain rejects the rest with `Common.ScoreInvalid`.
- Contract names that clash with Domain types got `Dto`: `RunLimitsDto`, `StageExecutionDto`, `RefinementRoundDto`, `RefinementQuestionDto`,
  `ChangeProposalDto`, `CheckpointDto`, `TaskSummaryDto`. The run resource is `AgentRunResponse` as the brief requires.
- `AgentRunPage` is `CursorPage<AgentRunResponse>` (shared common type), not a separate record.
- `ReviewFindingKind` is a new API enum (Design, Pattern, Other) because the domain type is a `[Flags]` enum (`ReviewFindingKinds`)
  that the contract serializes as an array.
- Enums `AgentRunKind`, `AgentRunStatus`, `EscalationKind`, `PipelineStage`, `StageOutcome`, `RefinementOutcome`, `CheckpointKind`,
  `SummaryOutcome` are the Domain enums.
- Request-body "minLength: 1" is expressed with `[StringLength(max, MinimumLength = 1)]`.
- `RunAccepted` headers (`Location`, `Retry-After`) and `GetAgentRun` `Retry-After` are in the action XML remarks only.
- `GET /agent-runs/{runId}/proposal` and the approval POST declare no 400, as the contract lists none.

## Requests for the lead

- At integration, WS3 should reuse `AgentRunResponse` (and `AgentRunResponse` types it nests) for `AssignTask`'s 202.
- Confirm the Score approach (int + Range) is acceptable, or provide a shared `ScoreDto`/JSON converter in `Contracts/Common`.
- Verify the `ReviewFindingKind` array mapping is what the runtime OpenAPI check (R14) expects.
