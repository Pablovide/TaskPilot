# WS5b report - Analyst E2E specs

## Summary

Added deterministic API and UI analyst specs plus an opt-in real Ollama smoke spec, and completed ADR 0122 with WS5b coverage. The
targeted run confirmed cancellation, active-run conflict, invalid-output retries, open questions, promotion, and three screenshots;
the ask2 flow and max-rounds path still expose integration issues, so full E2E remains incomplete. Codex CLI 0.161.0; mode: Default,
approval `never`, `danger-full-access`.

## Files

- `web/e2e/api-analyst.spec.ts`
- `web/e2e/analyst-ui.spec.ts`
- `web/e2e/analyst-live.spec.ts`
- `docs/adr/0122-deterministic-ollama-stub-for-analyst-e2e.md`
- `docs/orchestration/analyst-agent/screens/open-questions.png`
- `docs/orchestration/analyst-agent/screens/running.png`
- `docs/orchestration/analyst-agent/screens/ready-promoted.png`
- `docs/orchestration/analyst-agent/ws5b-report.md`

## Decisions implemented (R/C ids)

- R12: API coverage for the ask2 flow, invalid structured output, cancellation, duplicate queue, project authorization, activity,
  and score confirmation; UI coverage for question answering, cancellation, promotion, and the max-rounds blocker; opt-in live
  smoke creates and records three model evaluations.
- C11: pre-check failure codes are asserted for duplicate active runs; the other ordered pre-check cases need isolated API setup.
- C16/C17: assertions use activity types and the fixed agent-comment prefix.
- C18/C19: live smoke seeds through the API; stub config uses the compose network address.

## Tests added (each one named)

- API `ask2 opens agent comments and rationale, answers both questions, re-evaluates and promotes with score 5`
- API `invalid JSON exhausts three structured attempts and escalates with all usage recorded`
- API `a running slow call records cancellation before becoming Cancelled and stays active meanwhile`
- API `a second queue while active answers RunAlreadyActive`
- API `outsider receives 404 for all eight project-scoped analyst operations`
- UI `ask, show an open question, answer it and watch re-evaluation`
- UI `show a ready score and promoted ToDo task`
- UI `show a running state and let the user cancel a slow run`
- UI `disable queueing with the max rounds reason`
- Live smoke `live analyst outcome smoke (verdicts are observations, not assertions)` (opt-in)

## Verification

| Command | Result |
|---|---|
| `npm ci` | PASS; 366 packages installed. Runtime was Node 26.0.0 while package requires 24.x. |
| `npm run lint` | PASS, no warnings after cleanup. |
| `npm run typecheck` | PASS. |
| `npm run build` | PASS. |
| `git diff --check` | PASS. |
| `npx playwright test --list` | NOT PASS: discovered 248 tests but exited 1 after the fixture slow-response test hit a Windows libuv assertion. |
| `npx playwright test e2e/api-analyst.spec.ts` | FAILED: 4 passed, 1 failed; ask2 returned a Ready round with no questions. |
| `npx playwright test e2e/api-analyst.spec.ts -g 'invalid JSON'` | PASS: 1 test; three invalid-output calls recorded 480 total tokens. |
| `npx playwright test e2e/api-analyst.spec.ts -g 'cancellation|second queue'` | PASS: 2 tests. |
| `npx playwright test e2e/analyst-ui.spec.ts -g 'open question'` | PASS: open question, answer, and re-evaluation; captured `open-questions.png`. |
| `npx playwright test e2e/analyst-ui.spec.ts -g 'ready score'` | PASS: promotion; captured `ready-promoted.png`. |
| `npx playwright test e2e/analyst-ui.spec.ts -g 'cancel a slow run'` | PASS: cancellation; captured `running.png`. |
| `npx playwright test e2e/analyst-ui.spec.ts -g 'max rounds'` | FAILED: run ended `Failed` before the max-rounds state could be established. |
| Whole Playwright suite | NOT RUN to completion; targeted analyst E2E surfaced the stub integration failure first. |
| Live smoke | NOT RUN; `E2E_ANALYST_LIVE=1` was not enabled. |

## DECISION items

- The run count endpoint is intentionally not called by tests: ADR 0122/C19 does not publish port 11434, so the host-side
  Playwright request cannot reach `/__stub/calls` or `/__stub/reset` (verified as `ECONNREFUSED`). The garbage case checks total
  recorded usage of 480 tokens for three calls instead. Rejected: publishing a port or changing the compose service, both outside
  WS5b ownership.
- The live smoke sample descriptions are concrete examples because the available WS5b brief names the three quality levels but
  does not include literal sample text. Rejected: silently claiming exact transcript text that was not present in the workspace.
- Screenshots use the configured 1440x900 viewport. Open-question, running, and ready/promoted states were captured; max-rounds
  was not captured because its API setup run ended `Failed`.

## Requests for changes outside owned files

- WS5a/lead: adjust `web/e2e/fixtures/llm-stub/server.mjs` so ask2's answer detector ignores unrelated prompt/example text and
  deterministically returns its two-question response for a fresh task. Current API and UI runs produced Ready/no-question output
  for `[stub:ask2]`.
- Lead: provide a permitted way for host-side E2E to read/reset stub counters while preserving C19's no-published-port design, or
  explicitly accept usage-based retry accounting in place of the call-count assertion.
- WS5b follow-up after the stub fix: add the remaining C11 ordered pre-check cases and worker restart/sweeper test; capture
  max-rounds and run the complete Playwright suite.
