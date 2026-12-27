# WS5 report - E2E, CI, screenshots

Branch `Pablovide/full-pipeline-ws5`. Status: done.

## Summary

The whole suite is green on Minimal and the two new Full specs are green with the override, on one stack built from this branch. No product
defect was found. One UI sign-in stalled once in the first Full run and was not seen again; its cause is not known (see "What failed first").

## Counts

| Run (profile Minimal) | Passed | Skipped | Failed | Time |
|---|---|---|---|---|
| Group 1 (18 files; shared state, with the two Full specs skipped) | 133 | 40 | 0 | 7.0 min |
| Group 2 (`board`, `task-attachments-links`, `task-detail-edit`) | 33 | 0 | 0 | 57 s |
| Group 3 (6 files) | 207 | 1 | 0 | 16 s |
| `smoke`, alone afterwards | 4 | 0 | 0 | 3 s |
| **Total, first run, no rerun** | **377** | **41** | **0** | |

The baseline was 358 passed and 31 skipped: +19 are the logic tests of WS4, +10 skipped are the Full tests. The other skips are the opt-in
specs (`ai` profile, live models) and cases that need a fresh stack or an extended host allow-list.

| Run (profile Full) | Passed | Failed | Time |
|---|---|---|---|
| Final run of both specs, in the CI order, after recreating api and worker | 10 | 0 | 2.0 min |

## Files

- New: `web/e2e/api-pipeline-full.spec.ts`, `web/e2e/pipeline-full-ui.spec.ts`, `docs/orchestration/full-pipeline/screens/*.png` (6).
- Changed: `web/e2e/support.ts` (helpers), `api-pipeline.spec.ts`, `agent-handover-ui.spec.ts`, `pipeline-live.spec.ts`, `.github/workflows/ci.yml`.
- Stubs: no defect found, not touched. `src/` and `web/src` not touched.

## Decisions implemented

F7 (checked in the real UI), F8 (E2E, CI, live JSON, screenshots), C1 (A1 checked), C6, C8, C11 (the tester's text is not in the run reason),
C12, C13.

## Tests added

`api-pipeline-full.spec.ts` (stage order, counters, escalation kind, task state):

- `the pass path runs the five stages and its proposal has the design notes and the static line` (also templates, `git apply --check`, timeline, run summary)
- `a design bounce goes back through the architect and the proposal has the revised notes`
- `a tester bounce goes to the implementer, then the reviewer and the tester again`
- `the fourth tester bounce escalates TestLoopLimit, blocks the task and can be retried`
- `a Worker restart in the middle of a run resumes at the next stage` (restart in the implementer's call; attempt 2; no stage recorded twice)

`pipeline-full-ui.spec.ts`:

- `a Full run in progress shows five chips, fits at 1280 and names its stage on the board` (no overflow of the document or of `main`)
- `a tester bounce shows both test loops with the tester's words`
- `the proposal shows the design notes and the static line, and its patch applies`
- `TestLoopLimit explains itself and the retry button starts a new run`
- `the timeline shows the unassignment and the repository sync request`

Existing tests extended: the Minimal pass test in `api-pipeline.spec.ts` runs `git apply --check`; the proposal test in
`agent-handover-ui.spec.ts` checks the "Validation" block with the Minimal sentence and that there is no "Design notes" block.

**Validation text:** no E2E locator pointed at the old caption line, so none needed a change; the assertion above is new.

**A1:** `api-done-sync-unassign.spec.ts` already covers F8: both entries, `coalesced` true and false, no `Unassigned` on the missing-context
escalation, no sync entry without a repository. Nothing was added there. It ran green; the screenshot with both lines is new.

**Live spec:** both JSON outputs now have `profile` (from the observed run), `stageTotals` (one entry per stage of that profile, also for a
stage that never ran), `reviewCycles` and `testCycles`. Not run, as the brief says; only linted and type-checked.

## Screenshots (`screens/`)

`full-run-in-progress`, `tester-bounce`, `proposal-design-notes`, `timeline-unassigned-sync`, `panel-1280` (1280x900), and `test-loop-limit`
(extra). The others are 1440x900. The 29 screenshots of older batches that the run rewrote were restored.

## CI

Two steps after the suite in the e2e job: recreate api and worker with the override, then run the two Full specs. Measured locally: 12 s
for the recreation and 2.0 min for the specs, below the 5 minutes. The workflow itself has not run: nothing was pushed.

## What failed first, and why

1. Two API tests expected `pass` / `bounce` in `detail.tester.outcome`. The contract has `StageOutcome` (`Pass`, `Bounce`). My error; fixed.
2. The UI test waited for the board chip to go from "Designing" to "Testing" by itself. The board does not poll (ADR 0121), so the chip
   stays until the board is loaded again. My error; the test now waits for the tester through the API and reloads.
3. **Once, cause unknown:** in the first Full run, a UI test stayed on "Loading..." after sign-in for 20 s and failed. The api log has no
   refresh request in that time, so the request did not reach the api. That run had no trace. It did not come back in three more runs of the
   UI spec, two of them after recreating api and worker, nor in 292 sign-ins in a row during a Worker restart. In CI the one retry covers it.

## Verification

| Command | Result |
|---|---|
| `docker compose ... up --build -d --wait` | exit 0 from the command itself; new PostgreSQL volume |
| `... -f docker-compose.e2e-full.yml up -d --no-deps --no-build --wait api worker` | exit 0; both containers have profile Full |
| `npm run lint`, `npm run typecheck` in `web/` | exit 0 each |

Not run: the .NET build and tests and `npm run build` on their own (no change in `src/` or `web/src`; the image build compiled both), the
live specs and the `ai` profile.

## Stack state

Up on Minimal, project `taskpilot`, api, worker and web healthy. No volume was removed. There was no PostgreSQL volume before, so no old
password or schema was in the way; the new one was created with a throwaway password. The old `taskpilot-sql-data` volume was left alone.

## DECISION items

1. The Minimal spec had no `git apply --check`, although F8 says so. One helper does it for both profiles: a temporary clone of the public
   repository at the run's base commit. Rejected: rebuilding the file from the diff, which proves nothing.
2. The in-progress and restart tests use `[stub:pipeline-slow]` (8 s per stage), which passes in Full too. Rejected: a new slow Full scenario.
3. `tester-bounce` shows a finished run with the bounced tester stage open, because the stub answers that scenario at once. The live chip
   states after a bounce are covered by the logic tests of WS4.
4. The timeline screenshot is taken in `pipeline-full-ui.spec.ts`, which already has a synced project, although it does not depend on Full.
5. The retry after TestLoopLimit ends in TestLoopLimit again, because the scenario always bounces. The test checks that the retry is accepted
   and that the new run starts from the planner with counters of its own.
6. CI uses `--no-deps --no-build`, so only api and worker are recreated, from the images already built.

## Requests outside owned files

None required. For information: the board chip of a running agent is only as fresh as the last board load. This is the documented
behaviour and the same in Minimal, but five stages make it easier to notice.
