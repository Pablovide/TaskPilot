# Review 1 fixes - task 3.6 (agent: Claude Code)

You fix the findings of `docs/orchestration/analyst-agent/review1.md` (read it whole first: evidence and suggested fix per finding)
on a branch from `feat/analyst-agent`. Read also `contract.md` (R1-R12, C1-C20), `status.md` (M1-M7), ADRs 0113-0122,
`docs/architecture/ai-layer.md` (Agent runtime) and the code each finding names.

## Decisions taken by the lead (implement them; record any further DECISION in code + report)

- **R1-01 + R1-02 (high).** A validated model output is never thrown away because of a concurrent task write, and the model is never
  called twice for one execution. After the handler's last model call, the effects are applied on FRESH tracked instances: discard
  the unit of work, re-read the run, the task, the project and the open round tracked, re-check, stage the effects, commit with the
  terminal transition. On `PreconditionFailed` at that commit, repeat re-read + re-apply up to 3 times with the output kept in memory
  (then Fail "The run failed unexpectedly."). Re-checks after the call: task blocked or no longer in Backlog -> the round is still
  stored (Ready, or NeedsAnotherRound / next round with the questions) and the promotion takes the R8 promotion-failure branch (round
  stays Ready, activity entry, run Succeeds); project archived -> R1-03. Design the seam so it stays generic (for example the handler
  returns `AgentRunOutcome.Succeeded` with an apply callback or a staged-effects object that the executor re-runs on fresh state);
  the abstraction change in `Domain.Impl/Agents/Runtime/Abstractions/` is allowed; amend ADR 0115/0116/0119.
- **R1-03 (med).** New C4 reason `"The project is archived."` in `AgentRunReasons`: checked at start (no model call) and at apply
  (nothing written). analyst.md failure table row.
- **R1-04 (med).** The per-attempt usage commit touches only the run row (usage, model, template): write it in a side scope like the
  heartbeat (keep the session's version bookkeeping coherent) so staged work of a handler is never committed mid-run. Unit test: a
  handler that stages a change before a call and then fails leaves nothing persisted.
- **R1-05 (med).** `AgentRunOutcome.Succeeded(ChangeProposal? proposal = null)`; the executor passes it to `run.Succeed`. Unit test
  with a fake Pipeline handler (a registered fake, not 3.8's) that succeeds with a proposal.
- **R1-06 (med).** `UpdateAsync` of `RefinementRoundRepository`, `TaskItemRepository` and `AgentRunRepository` throws
  `InvalidOperationException` for a Detached aggregate ("load it tracked") instead of attaching it; fix every caller the tests or the
  E2E reveal. Give the Domain.Tests fakes the same guard where they model repositories used by the runtime/analyst/agents services
  (reject updates of instances they did not hand out), so fakes stop hiding EF behaviour.
- **R1-07 (low).** `AddAgentWorker` refuses `Heartbeat * 2 > Sweep.HeartbeatTimeout`; `.env.example` comment.
- **R1-08 (low).** Accepted as noise (acked no-ops); document it in messaging.md (one sentence). No code change.
- **R1-09 (low).** Document in `activity.md` (G6 query) and agent-run.md that `StartedAt` / `durationMs` cover the last attempt; no
  new column.
- **R1-10 (low).** `FinishAsync` re-applies the recorded template id on the fresh run.
- **R1-11 (low).** The LLM call line carries the run attempt as its own field (`call {n}`, `run attempt {a}`); `IAgentRunLog.LlmCall`
  may gain a parameter (lead-owned port, you may change it and `LoggerAgentRunLog`).
- **R1-12 (low).** `LogAttemptFailedDetail` only in Development (inject `IHostEnvironment` in the consumer).
- **R1-13 (low).** No "Reply" on agent question comments of a refinement round; instead a link/button "Answer in refinement" that
  focuses that question's answer box. Keep Reply on other comments.
- **R1-14 (low).** Deferred (DECISION in ADR 0121: the "n questions" board chip needs a board field; out of 3.6 scope).
- **R1-15 (low).** One timeline entry: the promotion failure is carried by the round's RefinementEvaluated entry (data
  `promotion: "Failed"` + error code) instead of a second entry; the UI renders it.

## Ownership

Everything the fixes need in `src/**`, `web/src/**`, `web/e2e/api-analyst.spec.ts`, `web/e2e/analyst-ui.spec.ts`,
`docs/architecture/**`, `docs/domain/activity.md`, `.env.example`, ADR amendments 0113-0122. NOT: migrations (if you need a column,
request it; the decisions above need none), `docs/api/**` (request), the status file, compose files.

## Tests

Unit tests for every fix (name them in the report), and three new E2E tests in `api-analyst.spec.ts`: (1) comment 3 s into
`[stub:slow]` -> run `Succeeded`, `attempt 1`, tokens = one call; (2) block 3 s into `[stub:slow]` -> run `Succeeded`, round `Ready`,
task Backlog and blocked, one `RefinementEvaluated` entry with the promotion failure; (3) archive the project 3 s into `[stub:slow]` ->
run `Failed "The project is archived."`, nothing posted. You cannot rebuild the shared stack (it runs from the lead's checkout): run
the unit tests; the lead rebuilds the stack after merging and runs the E2E. Make the specs compile (`npx tsc --noEmit` in web/).

## Must pass

From `src/`: `dotnet build TaskPilot.slnx -c Release` (0 warnings), `dotnet format TaskPilot.slnx --verify-no-changes`,
`dotnet test TaskPilot.slnx -c Release`; from `web/`: `npm run lint`, `npm run typecheck`, `npm run build`, raw-colour /
arbitrary-value grep 0 in touched files.

## Rules

Pablo is NOT available: never ask, never use Orca `ask`, never prompt; decide and record. Never push, never force, never rewrite
history, never commit secrets, never add packages. Commit with the `caveman-commit` skill, no agent attribution, no
`Co-Authored-By`, the configured identity. Report: `docs/orchestration/analyst-agent/review1-fix-report.md` (per finding: fixed /
how / tests / DECISION; verification table; requests), committed, plus `worker_done`. Finish in one turn: wait for long commands in
the same turn, never end a turn without `worker_done`.
