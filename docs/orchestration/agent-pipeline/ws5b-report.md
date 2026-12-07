# WS5b report - Pipeline E2E specs

Agent: Claude Code. Retry dispatch `ctx_5467eef87bce` on the same worktree. It builds on the first attempt's commit `46a247d`
(`ctx_c8bccee5574e`), which hit the session limit. Never pushed.

## Summary

Covered the 3.7 + 3.8 pipeline end to end on the e2e stack:

- API spec: hand-over, stages, Doing then Review, proposal, patch, summary, bounce, loop, bad-edit, cancel and reassign,
  the C13 pre-check order, first assignment, outsider 404 on every new or changed operation, memory hash and Worker restart.
- UI spec: dialog 05, chip progress, board agent chip, cancel and reassign back to a human, missing-context question and
  summary in Task memory, proposal, diff and patch download.
- Pure-helper logic tests, the smoke update for idle agent reassignment, and ActivityTypes 15 -> 19.

The retry fixed the first attempt's root-cause analysis and widened its coverage:

- **D1 (blocks every successful-pipeline case)** is a stub defect, not a Worker defect. The LLM stub answers with PascalCase enum
  values. The Worker's schema validator matches enum members exactly, so every Implementer answer is rejected.
- **D2** is a confirmed web defect: the hand-over dialog stays open after the 202.

Six cases are `test.fail` with the defect id: four API cases and one UI case for D1, one UI case for D2. Everything else passes.
Whole suite (284): 260 passed, 23 skipped, 1 failed. The failure was a cancellation race (D3), now retried; on rerun that test passed 3/3.

## Files

- `web/e2e/api-pipeline.spec.ts` (rewritten)
- `web/e2e/agent-handover-ui.spec.ts` (rewritten)
- `web/e2e/logic.spec.ts` (first attempt's pipeline helper tests, plus 3 hand-over helper tests in this retry)
- `web/e2e/smoke.spec.ts` (Reassign enabled on an idle agent-assigned task)
- `web/e2e/support.ts` (first attempt: `stubMemoryHash`, `restartWorker` scoped to the compose project)
- `docs/orchestration/agent-pipeline/screens/handover-dialog.png`, `run-panel-running.png`, `board-agent-card.png`,
  `task-memory.png` (1440x900)
- `docs/adr/0134-deterministic-ollama-stub-for-agent-pipeline.md` (spec part)
- `docs/orchestration/agent-pipeline/ws5b-report.md`

The fifth requested screenshot, "proposal with diff" (`proposal-diff.png`), is NOT captured. The UI case that would write it is
blocked by D1; it is written automatically once D1 is fixed.

## Decisions implemented (P/C ids)

- **P3 / C12 / C13**
  - Full pre-check order on one task that fails every later check: 404 outsider -> 428 no If-Match -> 412 stale If-Match ->
    400 no instruction -> 409 `Projects.RepositoryNotSynced` -> (link + sync) `Tasks.AgentHandoverNotAllowed` -> (ToDo + block)
    `Tasks.Blocked` -> (unblock) 202 -> second hand-over `Agents.RunAlreadyActive` (before the domain's `Tasks.SameAssignee`).
  - `Projects.Archived` wins on an archived project whose task also fails every later check.
  - Agent -> human while running: 409 `Tasks.AgentRunActive`; after cancellation: 200.
  - First assignment to the agent: 202, `Assigned` plus `AgentHandover`, no `Reassigned`.
- **P4 / C15 / C17 / C25**
  - The missing case: Partial agent summary, and the memory section reaches the stub (16-hex hash).
  - The success case expects a Completed summary.
  - The loop and bad-edit cases expect a Partial summary.
- **P5**
  - Row 1 + 2: activity moves ToDo -> Doing -> Review (D1-blocked).
  - Row 4: Backlog, delegating human, `Question: ...` in the hand-back context note, branch kept.
  - Row 5: blocked flag, assignee still the agent, status Doing (bad-edit passes; loop is D1-blocked).
- **P6 / C5 / C8**
  - Bad edit: Escalated Blocked, only the Planner stage recorded, and the run total equals Planner plus three Implementer
    attempts.
  - Restart: attempt 2, Planner not re-run (D1-blocked for the final Succeeded).
- **P8 / C20 / C21**
  - Proposal shape and files.
  - Diff content.
  - Patch: `text/x-diff`, `attachment`, `TP-n-run-<8 hex>.diff`, no BOM, body equal to the proposal diff (D1-blocked).
- **P10 / C26 / C27**
  - Dialog 05 agent step, including the task-memory box.
  - Run panel: Planner running -> done, Implementer running.
  - The Reassign lock with "Cancel the agent run first.".
  - Board chip (`Planning` / `Implementing` / `Reviewing n/3`), cancel, reassign back to a human.
  - Missing-context question and summary in Task memory.
  - Proposal region, diff group, Download patch filename (D1-blocked).
- **P12 / C24**: throwaway projects linked to `octocat/Hello-World`. Network cases skip with the probed reason when github.com is
  unreachable.
- **WS4 requests**
  - Pure helpers: `parseUnifiedDiff`, `stageChipLabel` / `describePipelineStages` / `reviewLabel`, `patchFileName` /
    `gitApplyCommand`, `handoverBlockers`, `missingContextQuestion`.
  - Activity copy for AgentStageCompleted / AgentHandover / SummaryAdded and `followUp`.
  - Smoke line 79 and ActivityTypes 19.

## Tests added (each one named)

`web/e2e/api-pipeline.spec.ts` (describe "agent pipeline API (repository network required)"):

- `handover runs Planner, Implementer, Reviewer and records a downloadable proposal and memory summary`: test.fail D1
- `review bounce loops once through Implementer and then succeeds`: test.fail D1
- `review loop escalates on the fourth bounce, flags the task blocked and keeps the agent assignee`: test.fail D1
- `an invalid repository search escalates as Blocked after three Implementer attempts`: passes (see DECISION 2)
- `a running pipeline refuses reassignment until cancellation completes`
- `Worker restart during a slow stage resumes from NextStage`: test.fail D1
- `hand-over pre-checks answer in the C13 order`
- `a project outsider receives 404 for every new or changed operation`: AgentRun list/get, proposal, patch, cancellation,
  summaries list/add, assignee to agent and to human; the outsider's cancel left no request
- `a missing planner context returns the task to Backlog and its delegator with the question, and the memory reaches the stub`
- `a first assignment to the agent is accepted with 202 and records the assignment`

`web/e2e/agent-handover-ui.spec.ts`:

- `dialog 05 hands over to the agent, the chips progress, the board shows the agent chip, and a cancelled run goes back to a human`
- `the hand-over dialog closes once the agent run is queued`: test.fail D2
- `a missing-context run shows its question and its summary in Task memory`
- `a successful run shows the proposal and its diff, downloads the patch and adds the summary to Task memory`: test.fail D1

`web/e2e/logic.spec.ts`:

- First attempt:
  - `AgentRunQueued (pipeline queued) -> "queued the pipeline"`
  - `AgentStageCompleted (review bounce) -> "completed the reviewer stage, cycle 2 (bounced the change back)"`
  - `AgentHandover (agent handover)`
  - `SummaryAdded (agent summary)`
  - `all 19 ActivityTypes have a case`
  - `run-finished copy explains choreography follow-up errors`
  - `stage chip labels cover queued, analyst, pipeline stages, unknown stage, and terminal runs`
  - `stage descriptions mark passes done, current stage running, bounce pending, and stopped stage blocked`
  - `patch filename uses the task key and first eight run-id hex characters`
  - `unified diff parser handles modify, create, delete, line numbers, notes, CRLF and removed header-like lines`
- This retry:
  - `hand-over blockers list every failing pre-check in the server's C13 order`
  - `hand-over blockers never report an input that is not known yet`
  - `the missing-context question is the newest planner or implementer question, trimmed`

`web/e2e/smoke.spec.ts`: the existing agent-assigned task check now expects Reassign enabled.

## ADRs written

- ADR 0134 (Accepted), spec part:
  - Throwaway projects on `octocat/Hello-World`, with a network skip.
  - Restart through both compose files.
  - The stub must answer in the schema's wire casing.
  - Defect-blocked specs keep their assertions under `test.fail` with the defect id.

## Verification

Stack: the lead's running e2e stack (web :3000, api :8080, e2e override, login/refresh limits 200/600), healthy, not rebuilt. The
Worker was restarted only by the restart spec, through `docker compose -f docker-compose.yml -f docker-compose.e2e.yml restart
worker` on the `taskpilot` project. Credentials came from the lead checkout `.env` into the process environment only, never printed.

| Command | Result |
|---|---|
| `npx playwright test` (whole suite, `web/`, 284 tests) | 260 passed (6 of them the expected `test.fail` cases), 23 skipped (opt-in suites: `E2E_AI`, `E2E_GIT_FILTER`, fresh-stack-only), 1 failed: `a first assignment to the agent is accepted with 202 and records the assignment`. Its cleanup cancellation got 412 (D3). The helper now retries 409/412; that test then passed 3/3 (`--repeat-each=3`), and a rerun of the whole `api-pipeline.spec.ts` gave 10/10 as expected. This was not a flaky pass: the run exposed D3, and the retry handles it |
| `npx playwright test e2e/logic.spec.ts e2e/smoke.spec.ts` | 123 passed, including the 3 hand-over helper tests added after the whole-suite run started |
| `npx playwright test e2e/api-pipeline.spec.ts` | 10 tests: 6 passed, 4 expected failures (D1) |
| `npx playwright test e2e/agent-handover-ui.spec.ts` | 4 tests: 2 passed, 2 expected failures (D1, D2) |
| `npm run lint` | PASS, 0 problems |
| `npm run typecheck` | PASS |
| `npm run build` | PASS (Next 16.4.6) |
| Raw colour / arbitrary-value grep on the touched e2e files | PASS, 0 hits |
| `git diff --check` | PASS |
| `src/`: dotnet build / format / test | NOT RUN: no backend file changed |

## Defects found (product and fixture; not fixed, per the brief)

### D1: LLM stub enum casing blocks every successful pipeline (owner WS5a / lead)

`web/e2e/fixtures/llm-stub/server.mjs`, `pipelineOutput`:

- The Implementer answer uses `kind: 'Modify'` / `'Create'`.
- The Reviewer answer uses `outcome: 'Pass'` / `'Bounce'` and `findings: ['Correctness']`.

The generated schemas (`docs/architecture/ai-schemas/implementer-output.schema.json`, `reviewer-output.schema.json`) only allow
`modify` / `create` / `delete`, `pass` / `bounce` / `blocked` and findings `design` / `pattern` / `other`. `LlmSchemaValidator`
compares enum members with `==` (`LlmSchemaValidator.cs:143`, `Same`). Every Implementer answer therefore fails as
`Llm.InvalidOutput`, and after three attempts the run escalates Blocked with "The model output was invalid after 3 attempts.".

Evidence:

- The live stub, asked inside its container, returns `"kind":"Modify"`.
- Worker log: three `LLM call failed: error Llm.InvalidOutput` per run, then
  `Pipeline.StageEnded ... stage=Implementer ... outcome=Escalated:Blocked`.
- `server.test.mjs:150-151` asserts the PascalCase values, so the stub's own tests lock the defect in.

The first attempt blamed the Worker; that was wrong.

Fix (WS5a-owned files, one-line each):

- Lower-case `kind` and `outcome`.
- Use a schema finding such as `['design']`.
- Update `server.test.mjs` to match.

Then remove `test.fail` from the five D1 cases. `proposal-diff.png` is written on the next run.

### D2: hand-over dialog stays open after a successful hand-over (owner WS4 / lead)

`web/src/components/task/AssigneeControl.tsx`: `agentTarget = target === "agent" && !isAgent` is derived from the live task.

The sequence:

1. The 202's `invalidateAfterRun` refreshes the task with the agent as its assignee.
2. `isAgent` turns true, so AgentForm unmounts before its mutate-level `onSuccess: onClose` runs.
3. The dialog re-renders as the human ReassignForm ("Reassign OSSQNRAJ-1" with the person picker).

This is the same pattern as the lead's earlier `mode` DECISION in the same file. Suggested fix: fix the target when the dialog
opens (as `mode` is), or close from the hook's `onSuccess`.

Test: `the hand-over dialog closes once the agent run is queued` (test.fail D2).

### D3: a cancellation racing the run start answers 412 and is lost (owner lead)

`POST /agent-runs/{id}/cancellation` sends no If-Match. Sent right after a 202 hand-over, while the Worker moves the run from Queued
to Running, it answers **412 `Concurrency.PreconditionFailed`** ("The resource changed since the version in If-Match"). The
cancellation is not recorded.

Evidence:

- Whole-suite run: first-assignment test, `412 {"code":"Concurrency.PreconditionFailed",...}`, traceId
  `00-3711e2c123e9b82344852bae5854586c-...`.
- An earlier run (`d127c360-…`): `cancellationRequestedAt` stayed null, and the run went on to the Implementer.

A request without If-Match should not get a 412. The server could retry its own optimistic-concurrency conflict, or answer
409 / 503 with `Retry-After`. The specs retry 409/412 up to five times (DECISION 3), so the suite is not flaky on it.

## DECISION items

1. **Defect-blocked cases keep their assertions under `test.fail(true, "<defect id>: ...")`**, so a fix shows as an unexpected
   pass. Rejected: `test.skip` (hides the contract) or weakening the assertions.
2. **The bad-edit case is not `test.fail`.** Its P6 contract holds today: Escalated Blocked, no Implementer stage, three attempts'
   usage. But D1 produces the same observable result for every scenario, so this case only discriminates the bad edit once D1 is
   fixed. Rejected: test.fail, which would turn the genuine pass into an unexpected-pass failure.
3. **`cancelRun` checks for 202 and retries a 409 or 412 up to five times** before waiting for the terminal state (D3).
   Rejected: fire-and-forget cleanup, which hid D3 in the first attempt.
4. **`Agents.ProviderNotConfigured` is not exercised.** The provider singleton has no DELETE, so it is observable only on a fresh
   stack; the C13 test records it as a `not covered` annotation. This is the same DECISION as `api-analyst.spec.ts`. Rejected:
   writing an invalid config to fake it.
5. **The UI flow test dismisses the stuck dialog (Escape) after the 202** so the run-panel, board and cancel legs run, while D2 is
   asserted in its own expected-failure case. Rejected: one test.fail around the whole flow, which hid the passing legs in the
   first attempt.
6. **The C13 test waits for the run to be Running before reading the ETag for the `RunAlreadyActive` step**, because the
   ToDo -> Doing move bumps the task version (a 412 otherwise).
7. **The UI specs hand over through the API** in the missing-context and success cases, so only the dialog flow test depends on
   D2.
8. **The restart helper takes the Worker container's compose project label** (`taskpilot`) and runs the required
   `docker compose ... restart worker` with both files from the repository root (first attempt).
9. **The cancelled UI task goes back to Ada**, because the picker hides the current assignee (first attempt).

## Requests for changes outside owned files

- **WS5a / lead (D1)**: lower-case the stub's `kind` / `outcome` values, use a schema finding value, and update `server.test.mjs`.
  Then drop `test.fail` from the five D1 cases (one line each) and rerun to capture `proposal-diff.png`.
- **WS4 / lead (D2)**: keep the agent target fixed while the dialog is open (`AssigneeControl.tsx`). Then drop `test.fail` from
  `the hand-over dialog closes once the agent run is queued`.
- **Lead (D3)**: make the cancellation endpoint resolve its own concurrency conflict with the run start, instead of answering
  412 to a request without If-Match.
