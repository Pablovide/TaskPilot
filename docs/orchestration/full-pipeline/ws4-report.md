# WS4 report - Web

Branch `Pablovide/full-pipeline-ws4`. Status: done.

## Summary

The task page shows a Full run with five chips that describe the current loop, "Test n/3", the design notes and the tester's text; the
proposal shows "Design notes" and "Validation" with the fixed static line. The board says "Designing" and "Testing". The chips of a
Minimal run are the same as before. The UI was checked with a mocked API only: no real Full run exists in this worktree (WS1, WS3).

## Files

- `web/src/lib/api/types.ts`: `architect` and `tester` stage details, `ChangeProposal.designNotes`.
- `web/src/lib/api/pipeline.ts`: `FULL_STAGES`, `stagesOf`, `testLabel`, `STATIC_VALIDATION_LABEL`, `splitTestSummary`, board labels, chip
  rules; `ESCALATION_TEXT` moved here from the panel so that it can be tested, with the TestLoopLimit text.
- `web/src/lib/activity.ts`: test loops in the sentence of a finished run.
- `web/src/components/task/AgentRunPanel.tsx`, `ProposalView.tsx`; a comment in `web/src/components/board/model.ts`.
- `web/e2e/logic.spec.ts`, `docs/design/components.md`.

## Decisions implemented

F7 in full; F0 (Minimal chips unchanged); C6 (fixed label in the stage detail, the API's line in the proposal); C8 (no test count on the
board); C11 (model output is plain text). The retry form needed no change: it accepts every escalated run.

## Tests added (`logic.spec.ts`)

Group "Full pipeline profile (9b, F7)":

- `the chips come from the profile: five for Full, three for Minimal, null, missing and unknown`
- `Full first run through: each stage runs in turn`
- `Full design bounce: the reviewer reads bounced, the architect runs and the implementer is pending again`
- `Full other bounce: the architect stays done and the implementer runs`
- `Full tester bounce: the tester reads bounced and the reviewer is pending, not done`
- `Full tester bounce then review running, then test running`
- `Full TestLoopLimit: only the tester is blocked`
- `Full StageLimit: the stage that was next is stopped and the outdated review is not done`
- `Full succeeded and queued`
- `Minimal chips are unchanged through every loop state`
- `testLabel stays between 1 and the limit and falls back to 3`
- `board labels: Designing for the architect and Testing for the tester`
- `the validation text splits into the server's fixed first line and the tester's words`

Timeline: five `AgentStageCompleted` cases (architect pass, architect again, tester pass, tester bounce, tester blocked) and
`a finished Full run reads with its review and test loops`. No existing assertion was changed.

## ADRs

None, as the brief says.

## Verification

| Command | Result |
|---|---|
| `playwright test e2e/logic.spec.ts` with the global setup switched off | 154 passed |
| `npm run lint`, `npm run typecheck`, `npm run build` | exit 0 each |
| Raw-colour / arbitrary-value grep of the touched source files | 0 matches |
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test` of `TaskPilot.Domain.Tests`, Release | 2492 passed |
| `dotnet test` of `TaskPilot.Api.Tests`, Release | first run 1 failed, 933 passed, 32 skipped; second run 934 passed, 32 skipped |

- The global setup logs in to the running stack, so the plain `npx playwright test e2e/logic.spec.ts` was **not run**. A throwaway config
  that only removed `globalSetup` ran the same file.
- The failed Api test was `ProcessRunnerTests.ProcessRunnerKillsTreeOnCancellation`. It ran at the same time as the web build,
  `dotnet format` and the Domain tests, and passed when the project ran alone. This branch changes nothing in `src/`. Load is the
  likely cause, not a proven one.
- Minimal against the base code: a throwaway test compared the old and the new `describePipelineStages` over 90480 generated runs
  (every list of up to three stage results, every status and next stage, profile Minimal and null): identical.

Browser check: `next start` with every API call mocked, a throwaway Playwright script, four states per width.

| Width | Document `scrollWidth` / `clientWidth` | Five chips | Three chips (Minimal) |
|---|---|---|---|
| 1280 | 1280 / 1280 | two rows | one row |
| 1440 | 1440 / 1440 | two rows | one row |

The states were running after a tester bounce, succeeded, TestLoopLimit and Minimal succeeded. The script also checked that the stage
details open with the keyboard, that `<b>` and `**` stay text, that a 300-character word wraps, and that the static line, the TestLoopLimit
text and the retry button are visible. All throwaway files are deleted.

Not run: the compose stack and the other E2E specs (WS5).

## DECISION items

1. The five chips wrap to a second row. Rejected: narrower chips, because the captions ("running · Review 2/3") would break and the Minimal
   chips would change.
2. The "outdated pass" rule applies to Full only. In Minimal it would change one case: a run stopped with the implementer next after a
   bounce shows the implementer as done today.
3. On an ended Full run an outdated pass reads "not run again", not "not run", because the stage did run.
4. In Full, a stage that had to run again when the run stopped reads "stopped", not the result of the loop before.
5. A bounce stays "bounced" until that stage runs again, also when another stage bounces in between.
6. The "Validation" block replaces the test text of the caption line in both profiles, so a Minimal proposal shows its same sentence there.
   Rejected: two layouts for one field.
7. "Test n/3" appears once the tester is next or recorded, like "Review n/3".
8. The finished-run sentence accepts an optional `testCycles`. Entries without it read as before.

## Requests outside owned files

- WS1 or lead: the data of `AgentRunFinished` has `reviewCycles` but no `testCycles`, so the timeline cannot show test loops yet. Add
  `testCycles` for Full runs in `AgentRunActivityData.Finished` and `AgentRunFinishedActivityHandler`, and document it in
  `docs/domain/activity.md`. The web already reads it.
- WS5: proposal assertions can use the headings "Design notes" and "Validation"; the chip list is still "Pipeline stages".
