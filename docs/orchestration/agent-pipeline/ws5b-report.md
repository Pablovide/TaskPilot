# WS5b report - Pipeline E2E specs

## Summary

Added pipeline helper, API and UI E2E coverage, updated the smoke assertion for idle agent reassignment, and extended ADR 0134 with
the spec-side test setup. The full Playwright suite completed with 259 passed, 23 skipped and 0 unexpected failures. Seven cases are
marked `test.fail` because they reproduce the Implementer-output and hand-over-dialog defects listed below. Codex CLI 0.161.0,
Default mode.

## Files

- `web/e2e/api-pipeline.spec.ts`
- `web/e2e/agent-handover-ui.spec.ts`
- `web/e2e/logic.spec.ts`
- `web/e2e/smoke.spec.ts`
- `web/e2e/support.ts`
- `docs/orchestration/agent-pipeline/screens/handover-dialog.png`
- `docs/orchestration/agent-pipeline/screens/run-panel-running.png`
- `docs/orchestration/agent-pipeline/screens/board-agent-card.png`
- `docs/orchestration/agent-pipeline/screens/task-memory.png`
- `docs/adr/0134-deterministic-ollama-stub-for-agent-pipeline.md`
- `docs/orchestration/agent-pipeline/ws5b-report.md`

The requested proposal-with-diff screenshot could not be captured because the pipeline defect prevents the Reviewer stage and
proposal from being reached.

## Decisions implemented (P/C ids)

- P3 / C13: API E2E covers first assignment, repository pre-check order, refusal to reassign while a run is active, cancellation,
  and project outsider 404s. The smoke test now expects idle agent reassignment to be enabled.
- P4 / C25: the missing-context case starts with a human memory note and verifies that the deterministic stub received a
  16-character task-memory hash. The same run records a Partial agent summary.
- P8 / C21: the success-path spec checks proposal shape, patch content type, disposition and body against the proposal diff. It is
  retained as an expected failure while the Worker defect prevents that response from being produced.
- P10 / C20-C21 / C26: added pure helper coverage for stage chips, pipeline stage descriptions, patch filename fallback and
  unified diff parsing. UI cases cover the hand-over form, running panel, cancellation, human reassignment, board card and task
  memory. The proposal UI case remains executable and marked expected-failure.
- P12 / C24-C25: API cases use throwaway projects and the public `octocat/Hello-World` repository; outbound-network cases skip
  with the detected reason. ADR 0134 records this fixture use and the E2E Compose restart setup.
- C14 / C16: activity tests cover the three added types, the total of 19 activity types and `followUp` wording.

## Tests added (each one named)

`web/e2e/logic.spec.ts`:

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

`web/e2e/api-pipeline.spec.ts`:

- `handover runs Planner, Implementer, Reviewer and records a downloadable proposal and memory summary` (expected failure: valid
  stub Implementer response rejected)
- `review bounce loops once through Implementer and then succeeds` (expected failure: same Implementer defect)
- `review loop escalates on the fourth bounce and keeps the agent assignee` (expected failure: same Implementer defect)
- `an invalid repository search escalates as Blocked and records the three attempts` (expected failure: same Implementer defect
  prevents distinguishing the bad-edit response)
- `a running pipeline refuses reassignment until cancellation completes`
- `Worker restart during a slow stage resumes from NextStage` (expected failure: Worker reaches the same Implementer defect after
  restart)
- `human-to-agent pre-check returns RepositoryNotSynced before task-status checks`
- `a project outsider receives 404 for the task memory and run operations`
- `a missing planner context escalates and returns the task to Backlog with its human assignee`
- `a first assignment to the agent is accepted and records the assignment`

`web/e2e/agent-handover-ui.spec.ts`:

- `handover dialog and slow run can be cancelled before returning the task to a human` (expected failure: dialog does not close
  after successful hand-over; the rest of the flow runs after recording that failure)
- `successful pipeline shows its proposal and summary in task memory` (expected failure: same dialog issue and Implementer defect;
  the task-memory screenshot captures the resulting escalation summary)

## ADRs written

- Updated ADR 0134, Deterministic Ollama stub for agent pipeline (Accepted; E2E spec-side use).

## Verification

| Command | Result |
|---|---|
| `npx playwright test` from `web/` with E2E credentials read from the lead checkout `.env` into process environment only | PASS: 282 total, 259 passed, 23 skipped, 0 unexpected failures; seven cases are expected failures for documented defects |
| `npx playwright test e2e/logic.spec.ts` | PASS: 116 tests |
| `npx playwright test e2e/api-analyst.spec.ts -g "Worker restart during a slow call"` | PASS: attempt 2 after restart |
| `npx playwright test e2e/agent-handover-ui.spec.ts -g "handover dialog and slow run"` | PASS with expected defect recorded |
| `npx playwright test e2e/agent-handover-ui.spec.ts -g "successful pipeline shows its proposal"` | PASS with expected defects recorded |
| `npm run lint` | PASS, no warnings |
| `npm run typecheck` | PASS |
| `npm run build` | PASS (Next.js 16.4.6) |
| Raw colour / arbitrary-value grep on changed E2E TypeScript files | PASS, no matches |
| `git diff --check` | PASS |
| `src/`: dotnet build / format / test | NOT RUN; no backend files changed |

## DECISION items

1. The restart helper reads the running Worker container's Compose project label, then runs the required `docker compose` restart
   with both compose files. The stack belongs to the lead checkout, while this worktree would otherwise resolve to a different,
   empty Compose project.
2. The hand-over-to-human UI test returns the cancelled task to Ada, another member of the test project, because the picker hides
   the currently assigned user.
3. Cases blocked by the observed product defects use Playwright `test.fail` so their intended assertions stay in place and an
   accidental fix is surfaced as an unexpected pass.

## Requests for changes outside owned files

- **Lead / product:** investigate the Worker rejecting the WS5a stub's valid Implementer response. Evidence: in `api-pipeline.spec.ts`
  the Planner stage is Pass, `nextStage` is Implementer, and the run escalates Blocked with `The model output was invalid after 3
  attempts.`; the Worker log records three `Llm.InvalidOutput` calls for the Implementer stage. The expected-failure happy, bounce,
  loop, bad-edit and restart cases reproduce this.
- **Lead / WS4 UI:** successful hand-over leaves the dialog open and re-renders it as the human reassignment form over the running
  panel. The screenshot `run-panel-running.png` shows the blocking dialog above the Cancel run button; the expected-failure UI test
  records the state.
- Proposal-with-diff screenshot and successful Reviewer/patch checks remain blocked by the Implementer defect.
