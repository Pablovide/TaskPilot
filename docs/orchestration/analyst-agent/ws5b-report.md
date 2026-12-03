# WS5b report - Analyst E2E specs

## Summary

Finished the deterministic analyst API and UI specs against the WS5a Ollama stub, the four screenshots, the opt-in live smoke
and the WS5b part of ADR 0122. An earlier Codex pass (commit 7941f19) left gaps; this pass completes them. All the API cases in the
brief exist, including the C11 pre-checks in order, activity, the outsider 404s and the Worker restart with sweeper recovery
(passes: `attempt: 2`).

Two defects outside WS5b files block parts of the flow. Their tests keep strict assertions and are marked `test.fail(...)`:

1. **WS5a stub, `[stub:ask2]`.** It answers Ready on the first call. `hasTwoAnswers` splits the prompt at
   "previous refinement rounds" (that phrase is in the `analyst.v1` system text) and then counts the two `Answer:` lines in the
   template's examples.
2. **Worker re-evaluation to NeedsAnotherRound.** When a re-evaluation evaluates round N as NeedsAnotherRound and opens round
   N+1, the Worker throws `InvalidOperationException` on every delivery (logged as "execution failed (InvalidOperationException),
   delivery attempt 1..3", then DeadLetter). The run ends `Failed` with "The run failed unexpectedly." and attempt 3. The usage is
   still charged: 510 tokens, which is three LLM calls that succeeded before the failed save. So max rounds cannot be reached for
   real.

The ask2 promotion paths (API and UI) and the real max-rounds path therefore wait on those fixes. The max-rounds screenshot is
taken with a mocked round list.

## Files

- `web/e2e/api-analyst.spec.ts` (rewritten)
- `web/e2e/analyst-ui.spec.ts` (rewritten)
- `web/e2e/analyst-live.spec.ts` (from 7941f19, unchanged)
- `web/e2e/support.ts` (appended: analyst helpers)
- `docs/adr/0122-deterministic-ollama-stub-for-analyst-e2e.md` (WS5b section)
- `docs/orchestration/analyst-agent/screens/open-questions.png`, `running.png`, `ready-promoted.png`, `max-rounds.png`
- `docs/orchestration/analyst-agent/ws5b-report.md`

## Decisions implemented (R/C ids)

- **R12 API.**
  - ask2 full flow (expected failure, defect 1).
  - garbage: Escalated Blocked, usage 3 x 160, stub call count +3.
  - slow: cancel, Running with `cancellationRequestedAt` first, then Cancelled.
  - Second queue answers 409 `Agents.RunAlreadyActive`.
  - Confirming the score after promotion answers 409 `Refinement.AlreadyPromoted`.
  - Activity: queued, started, finished with model `stub-model` and tokens, refinement evaluated.
  - Outsider gets 404 on all eight operations.
  - Worker restart: sweeper re-queues, attempt 2, Succeeded.
- **C11.** Each code is covered: provider not configured (conditional), not Backlog, blocked, unanswered questions, max rounds
  (expected failure, defect 2). The order is shown by blocking a task that also has unanswered questions (or used every round):
  the queue still answers the earlier code.
- **C14.** `analyst.canQueue` / `reason` / `roundsUsed` are asserted on the round list.
- **C15.** `reevaluationQueued` false after the first answer, true with a Queued run after the last one (ask2 test).
- **C16/C17.** Activity `data` fields and the `Model` / `TokenUsage` columns. Agent comment prefixes: `Analyst (round n): proposed
  score s.`, `Question i/m:`, `Analyst (round 1): ready for ToDo with score 5.`
- **C19.** The stub stays on the compose network. Counters are read inside its container.
- **R11/R12 UI.**
  - Ask analyst; open question; disabled reason "Answer the open questions first."; answer in the checklist; "The analyst is
    re-evaluating."
  - Two answers lead to promotion (expected failure, defect 1).
  - Ready and promoted.
  - Running and cancel.
  - Max-rounds reason (mocked list).
  - Screenshots at 1440x900.
- **Live smoke.** `E2E_ANALYST_LIVE=1`: three tasks (vague, medium, clear), one queue each, 10 min each, JSON to
  `web/test-results/analyst-live.json`. Only infrastructure errors fail it.

## Tests added (each one named)

API (`api-analyst.spec.ts`, describe "analyst API against the deterministic Ollama stub (R12)"):

- `ask2 opens agent comments and rationale, answers both questions, re-evaluates and promotes with score 5` (expected failure,
  defect 1)
- `invalid JSON exhausts three structured attempts and escalates Blocked with all usage recorded`
- `a running slow call records cancellation first, then ends Cancelled`
- `a second queue while a run is active answers 409 Agents.RunAlreadyActive`
- `C11 pre-checks answer 409 in order > no provider configured answers 409 Agents.ProviderNotConfigured` (skips unless no
  provider exists yet)
- `C11 pre-checks answer 409 in order > a task outside Backlog answers 409 Tasks.InvalidTransition`
- `C11 pre-checks answer 409 in order > a blocked Backlog task answers 409 Tasks.InvalidTransition`
- `C11 pre-checks answer 409 in order > unanswered questions answer 409 Refinement.QuestionsUnanswered, before the blocked check`
- `C11 pre-checks answer 409 in order > max rounds via [stub:ask1] answers 409 Refinement.MaxRoundsReached, before the blocked
  check` (expected failure, defect 2)
- `a ready verdict promotes at once; confirming the score afterwards answers 409 Refinement.AlreadyPromoted`
- `activity records queued, started, finished (model and tokens) and refinement evaluated`
- `outsider receives 404 for all eight project-scoped analyst operations`
- `a Worker restart during a slow call: the sweeper re-queues the run and it finishes with attempt 2`

UI (`analyst-ui.spec.ts`, describe "analyst refinement UI (R11/R12)"):

- `ask the analyst, see the open question and the disabled reason, answer it in the checklist, watch the re-evaluation`
  (`open-questions.png`)
- `two questions answered in the checklist trigger a re-evaluation that promotes the task to ToDo` (expected failure, defect 1)
- `a ready verdict shows the score and the task promoted to ToDo` (`ready-promoted.png`)
- `a slow run shows Running and can be cancelled` (`running.png`)
- `max rounds reached: Ask analyst is disabled with the reason (round list mocked)` (`max-rounds.png`)

Live (`analyst-live.spec.ts`, opt-in):

- `live analyst outcome smoke (verdicts are observations, not assertions)`

## Verification

The stack is the lead's e2e stack (`docker-compose.yml` + `docker-compose.e2e.yml`, no profile `ai`). Credentials come from the
lead checkout's `.env`.

| Command | Result |
|---|---|
| `npx playwright test e2e/api-analyst.spec.ts` | PASS: 12 passed (2 of them expected failures), 1 skipped (no-provider: a provider already existed). 1.1 min. |
| `npx playwright test e2e/analyst-ui.spec.ts` | PASS: 5 passed (1 expected failure). 1.2 min. |
| `npx playwright test` (whole suite, run 1) | 233 passed, 2 failed, 23 skipped, 258 total (19.1 min). Failure 1 was `smoke.spec.ts` "sign in, browse … filter": the Blocked filter showed 5 cards. Cause: these analyst specs blocked tasks in the seeded "TaskPilot Platform" project. Fixed: both specs now use a throwaway project (archived in `afterAll`), and the 4 polluted tasks were unblocked through the API. Failure 2 was `project-settings.spec.ts` repository lifecycle (outbound network): it timed out waiting for the sync POST, and it passed on rerun (flaky, not analyst code). |
| `npx playwright test` (whole suite, run 2, after the fix) | 234 passed, 1 failed, 23 skipped, 258 total (12.8 min). The failure was `smoke.spec.ts` "wrong password shows an error": the login POST did not arrive within the timeout (login rate limit after the suite's many sign-ins). Rerun of `smoke.spec.ts` alone: 4/4 passed. |
| `npx playwright test e2e/smoke.spec.ts e2e/project-settings.spec.ts e2e/api-analyst.spec.ts e2e/analyst-ui.spec.ts` | PASS: 27 passed, 1 skipped (4.0 min) |
| Live smoke (`E2E_ANALYST_LIVE=1`, profile `ai`) | NOT RUN: the stack runs without profile `ai` and the brief forbids changing services; the test skips without the variable. |
| `npm run lint` | PASS |
| `npm run typecheck` | PASS |
| `npm run build` | PASS |
| Raw-colour / arbitrary-value grep on touched files | PASS (0) |
| `dotnet build TaskPilot.slnx -c Release` | PASS, 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | PASS |
| `dotnet test TaskPilot.slnx -c Release` | PASS: Domain 1980/1980; Api 756 passed, 14 skipped (live), 0 failed |

The failure causes were checked against the live stack. The ask2 task's round 1 was `Ready` with no questions after the first
run. The ask1 re-evaluation run was `Failed` / "The run failed unexpectedly." / attempt 3 / 510 tokens. Its worker log shows
`InvalidOperationException` on all three deliveries.

## DECISION items

- **Stub counters and Worker restart through `docker exec` / `docker restart`.** Why: the stub port is unpublished (C19), and the
  brief allows restarting the Worker. Without Docker, the count assertion is skipped with an annotation and the restart test
  skips. Rejected: publishing port 11434.
- **Known defects as `test.fail(...)` with strict assertions.** Why: the suite stays green, and the marker must come off when the
  defect is fixed (Playwright then reports "expected to fail but passed"). Rejected: plain failing tests (a red suite for defects
  outside WS5b) and `test.skip` / `fixme` (the code would not run).
- **Provider-not-configured case is conditional.** Why: there is no DELETE for the provider singleton. The spec observes the 409
  in `beforeAll` only if no provider exists yet, and skips otherwise. Rejected: writing a broken config to fake "none".
- **Max-rounds screenshot uses a mocked round list.** Why: defect 2 blocks the real state. The test takes a real ask1 round and
  serves the C14 list through `page.route` as three NeedsAnotherRound rounds with `reason: Refinement.MaxRoundsReached`. Comments
  on that screenshot are the real ones (round 1). Rejected: no screenshot.
- **C11 order is checked pairwise.** The test blocks a task that has unanswered questions (or used every round) and checks that
  the earlier code still wins. Archived is not covered: it is an existing project rule and not one of the brief's five cases.
- **Screenshots move the pointer off before capture.** Why: after the click, the hover style made the `aria-disabled` "Ask
  analyst" look enabled. This is a possible UI note for WS4: hover overrides the disabled look.
- **Kept from 7941f19 (Codex pass).**
  - Live-smoke sample texts are concrete examples: the brief names the three levels but gives no literal text.
  - The live smoke endpoint defaults to `http://ollama:11434`, overridable by `TASKPILOT_OLLAMA_URL` / `E2E_OLLAMA_ENDPOINT`.
- **Throwaway project for the analyst specs.** Why: blocked and promoted analyst tasks in the seeded project broke the smoke spec's
  filter counts. Rejected: unblocking in `afterAll` only, which still leaves promoted cards on the seeded board.
- **Other screenshots restored.** The whole-suite run rewrites the screenshots of other tasks (attachments-activity, git-repositories, kanban-frontend, users-rbac, walking-skeleton). They were restored with
  `git checkout`, not committed.

## Requests for changes outside owned files

- **WS5a / lead: `web/e2e/fixtures/llm-stub/server.mjs`.** `hasTwoAnswers` must only look at the user message's
  `<section name="previous-rounds">` block, not the system text. For example: take the text between
  `<section name="previous-rounds">` and the next `</section>` of the user message, and count `Answer \d+:` lines whose value is not
  `(not answered)`. Then remove `test.fail` from the two ask2 tests.
- **Lead / WS2 (Worker / AnalystEffects / AgentRunSession).** Fix the re-evaluation that ends NeedsAnotherRound (evaluate Open
  round N + open round N+1 in one save). Today it throws `InvalidOperationException` on every delivery and the run is Failed.
  - Likely place: `AgentRunSession.CommitAsync` ("The run could not be saved (…)") or a save conflict between the evaluated round
    and the new one.
  - Logging the exception message (not only its type) in `AgentRunConsumer` at Warning would make this diagnosable.
  - Then remove `test.fail` from the max-rounds API test and switch the max-rounds UI test to the real path.
- **Lead (optional).** An admin way to clear the provider config (or a fresh-volume CI order where `api-analyst.spec.ts` runs
  before any provider is set) would make the no-provider case run always.
