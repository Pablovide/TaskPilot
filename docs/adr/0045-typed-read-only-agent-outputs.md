# ADR 0045 - Typed read-only agent outputs and explicit proposal approval

- Status: Proposed; the approval endpoint is dropped by [0164](0164-agents-deliver-to-git.md) (the approval is the review of the pull request)
- Date: 2026-10-22

## Context
R11 exposes the analyst output and the pipeline proposal read-only and typed, and describes an explicit approval endpoint
(Could, #14). The domain stores `ChangeProposal` (plan, design notes, patch, test summary) and the `StageExecution`s, but not
the analyst rationale, and `AgentRun` has no approval command. Repository access is read-only (ADR 0009).

## Decision
- `RefinementRound` exposes questions, proposed and confirmed score, outcome and `isReady`; the analyst rationale (R11 `rationale`) is NOT delivered until the domain persists it; R11 is only partially applied. The run exposes `reason` (R7), mapped from the domain `FailureReason`.
- `GET /agent-runs/{runId}/proposal` returns `ChangeProposal`: plan, designNotes, unified-diff patch, testSummary and
  `reviewerFindings` derived from the Reviewer stage executions (cycle, outcome, finding kinds, rationale).
- `POST /agent-runs/{runId}/proposal/approval` (Could) records an explicit human approval, never automatic. It applies
  nothing to the repository. It needs a new `AgentRun.ApproveProposal` command, so it is Proposed and awaits confirmation.

## Options considered
- Return raw stage outputs only: rejected, the UI needs the typed proposal.
- Apply the patch on approval: rejected, the repository is read-only (ADR 0009).
- Drop the approval endpoint: rejected, R11 mandates the path; kept as Could.

## Consequences
Two domain requests: persist the analyst rationale (or drop it from R11), and add `AgentRun.ApproveProposal` with errors
`Agents.ProposalNotFound` and `Agents.ProposalAlreadyApproved`. Until then the endpoint is a contract placeholder.
