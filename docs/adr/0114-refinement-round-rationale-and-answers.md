# ADR 0114 - Refinement round rationale, re-evaluation, analyst availability and the answer response

- Status: Accepted
- Date: 2026-12-03
- Implements: R8, R9, C7, C10, C11, C12, C14, C15, C16 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0043](0043-refinement-answers-as-comments.md) (answers as comments), [0044](0044-run-cancellation-and-single-active-run.md),
  [0113](0113-agent-run-lifecycle-additions.md)

## Context

The analyst's reasoning was not persisted (gap R11), an evaluation could not record a revised score, the UI had no
non-admin way to know whether "Ask analyst" would be accepted, and answering the last question could not tell the client that
the analyst was re-queued.

## Decision

- **Rationale on the round.** `RefinementRound.Create(..., string rationale, AgentRunId? producedBy, now)` stores `Rationale`
  (trimmed, 1-2000, else `Refinement.RationaleRequired`) and `ProducedByRunId`.
- **Re-evaluation records the latest proposal.** `Evaluate(verdict, Score proposedScore, string rationale, AgentRunId?
  evaluatedBy, now)` replaces the old overload: `ProposedScore` takes the new proposal, Ready also sets `ConfirmedScore` to it,
  NeedsAnotherRound keeps it null; `EvaluationRationale` and `EvaluatedByRunId` are stored. `RefinementRoundEvaluated` carries
  `RoundNumber`, `ProposedScore`, `ConfirmedScore` and `QuestionCount` so the activity handler needs no extra read.
- **Run ids are nullable.** DECISION: `producedBy` / `evaluatedBy` are `AgentRunId?` because the demo seed and rounds created
  before 3.6 have no run; every analyst-made round passes its run. Rejected: a fake run id (dangling FK).
- **`Refinement.AlreadyPromoted`** is now a DomainError (409); the application still checks the task status because a round
  cannot see its task.
- **Analyst availability (C14).** `RefinementRoundList.analyst = {canQueue, reason, activeRunId, roundsUsed, maxRounds}`, where
  `reason` is the 409 code the queue would answer first, in the order of C11: `Projects.Archived`, `Agents.ProviderNotConfigured`
  (409 here, a Conflict copy of the 404 error with the same code and text, C12), `Refinement.MaxRoundsReached` ("rounds left" =
  an Open round exists or fewer than `MaxRounds` rounds, C10), `Refinement.QuestionsUnanswered`, `Tasks.InvalidTransition`,
  `Agents.RunAlreadyActive`. No new operation (66 stay).
- **Answer response (C15).** `AnswerRefinementQuestion` returns `RefinementAnswerResult {round, reevaluationQueued,
  reevaluationNotQueuedReason, run}`. The answer commits first; the re-evaluation queues in a second unit of work with the same
  pre-checks, so a failed pre-check never rolls back the answer.
- **`MaxRounds`** is configurable (`Agents__Analyst__MaxRounds`, 1..10, default 3), so `roundNumber` allows up to 10 in the
  contract.

## Consequences

- Migration (lead): `Rationale nvarchar(2000) NOT NULL` (existing rows `''`), `EvaluationRationale nvarchar(2000) NULL`,
  `ProducedByRunId` / `EvaluatedByRunId` FKs to `AgentRuns` with indexes.
- The demo seeder passes a fixed rationale and no run.
- WS3 computes availability with the same pre-check code as the queue, so the two cannot drift.

## Options considered (rejected)

- A separate availability endpoint: a 67th operation and another request on every task detail load.
- Returning only the round from the answer: the UI could not explain why the analyst did not run.
