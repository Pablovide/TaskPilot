# WS4 report: agents

## Summary
`docs/api/modules/agents.yaml` defines 14 operations: refinement rounds and answers, the analyst trigger, agent runs (list, get,
cooperative cancel), the read-only pipeline proposal with the Could approval, and task memory (checkpoints, summaries). Agent
work is `202` + `Location` + polling (R7). `AgentRun` is the single run schema other modules link to. Design only; no src/ or
web/ changes.

## Files
- docs/api/modules/agents.yaml
- docs/api/flows/refinement.md
- docs/api/flows/agent-run.md
- docs/adr/0042-async-agent-work-202-polling.md (Accepted)
- docs/adr/0043-refinement-answers-as-comments.md (Accepted)
- docs/adr/0044-run-cancellation-and-single-active-run.md (Accepted)
- docs/adr/0045-typed-read-only-agent-outputs.md (Proposed)
- docs/orchestration/api-contracts/ws4-report.md

## Decisions implemented
- R1: kebab-case plural paths, PascalCase operationIds, `x-moscow`, `x-domain-command`, enums with C# member names.
- R2: every 4xx uses the shared `Problem` responses; domain codes are named in operation descriptions.
- R4: every operation `x-authz: ProjectAccess`; inaccessible resources return 404.
- R5: commands as sub-resources (`answer`, `confirmed-score`, `cancellation`, `approval`).
- R7: `QueueAnalystRun` and `CancelAgentRun` return 202 + `Location` + run; `GetAgentRun` is the polling target.
- R9: `ListTaskAgentRuns` is cursor-paginated (`Limit`, `Cursor`, `CursorPage`).
- R11: `RefinementRound` and `ChangeProposal` are typed and read-only; approval is `POST /agent-runs/{runId}/proposal/approval` (Could).
- R8 is not used here: no operation edits task fields (see DECISION on memory appends).

## Operations
| operationId | method | path | x-moscow | x-domain-command |
|---|---|---|---|---|
| ListRefinementRounds | GET | /tasks/{taskId}/refinement-rounds | must | query |
| GetRefinementRound | GET | /refinement-rounds/{roundId} | must | query |
| AnswerRefinementQuestion | POST | /refinement-rounds/{roundId}/questions/{questionId}/answer | must | RefinementRound.AnswerQuestion |
| ConfirmRefinementScore | PUT | /refinement-rounds/{roundId}/confirmed-score | must | RefinementRound.ConfirmScore |
| QueueAnalystRun | POST | /tasks/{taskId}/analyst-runs | must | AgentRun.Queue |
| ListTaskAgentRuns | GET | /tasks/{taskId}/agent-runs | must | query |
| GetAgentRun | GET | /agent-runs/{runId} | must | query |
| CancelAgentRun | POST | /agent-runs/{runId}/cancellation | must | AgentRun.Cancel |
| GetAgentRunProposal | GET | /agent-runs/{runId}/proposal | must | query |
| ApproveAgentRunProposal | POST | /agent-runs/{runId}/proposal/approval | could | AgentRun.ApproveProposal (not in domain) |
| ListTaskCheckpoints | GET | /tasks/{taskId}/checkpoints | should | query |
| AddTaskCheckpoint | POST | /tasks/{taskId}/checkpoints | should | TaskItem.AddCheckpoint |
| ListTaskSummaries | GET | /tasks/{taskId}/summaries | should | query |
| AddTaskSummary | POST | /tasks/{taskId}/summaries | should | TaskItem.AddSummary |

## Domain commands NOT exposed and why
- `AgentRun.Start`, `Interrupt`, `AddUsage`, `RecordStage`, `Succeed`, `Fail`, `Escalate`: driven by the Worker, never by a client.
- `AgentRun.Queue` for `Pipeline` kind: queued by the reassignment to the agent (`PUT /tasks/{taskId}/assignee`, R6, WS3).
- `RefinementRound.Create`, `Evaluate`, `ToReadyRefinement`: worker/handler commands after an Analyst run (refinement-round.md).
- `TaskItem.PromoteToToDo`: handler after `RefinementRoundEvaluated`; human Backlog to ToDo is not allowed (ADR 0015).
- `AiProviderConfig.*`: WS2 (admin).

## Lint result
`npx @redocly/cli@latest lint docs/api/modules/agents.yaml`: valid, 0 errors, 0 warnings, no rule disabled.

## DECISION items
1. `AnswerRefinementQuestion` takes `{ body }` and creates the comment atomically (ADR 0043) instead of a `commentId`.
2. One active run per task: 409 `Agents.RunAlreadyActive` on `QueueAnalystRun` (ADR 0044).
3. `ConfirmRefinementScore` after promotion returns 409 `Refinement.NotReady`; the domain cannot detect it.
4. Checkpoints and summaries lists are not paginated (R9 does not list them), `items` envelope; appends need no `If-Match`.
5. `ApproveAgentRunProposal` kept as Could although the domain has no command (ADR 0045, Proposed).
6. `AgentRun` includes `stages`, so list items carry stage outputs (one run schema, as the brief requires).
7. The analyst `rationale` of R11 is not exposed: the domain does not persist it.

## Requests for changes outside owned files
- Domain: add `AgentErrors.RunAlreadyActive` (Conflict), `ProposalNotFound` (NotFound), `ProposalAlreadyApproved` (Conflict) and `AgentRun.ApproveProposal(by, now)`.
- Domain/application: persist the analyst rationale if R11 should expose it; detect "task already promoted" for `ConfirmScore`.
- common.yaml (SHARED-CANDIDATE): response `RunAccepted` (202 + Location + Retry-After + `AgentRun`), schemas `AgentRun` and its enums, `Score`, `TokenUsage` (WS3 activity entries need `TokenUsage`).
- Lead: wire the paths into openapi.yaml, index ADRs 0042-0045, add `Retry-After` handling to conventions.md.
- WS3: `PUT /tasks/{taskId}/assignee` should reuse the `RunAccepted` shape; the comment creation used by `AnswerRefinementQuestion` is the WS3 comment command.
