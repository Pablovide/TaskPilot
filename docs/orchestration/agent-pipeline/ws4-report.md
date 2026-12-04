# WS4 report - Web: hand-over dialog, run panel, proposal and diff, task memory, board chip

Branch `Pablovide/feat-agent-pipeline-ws4` (from `feat/agent-pipeline` with WS0 integrated), commit `c1e9308` (code, ADR, component
rows) plus this report. Never pushed.

## Summary

Built the P10 web against the final WS0 contract. Dialog 05 gets a Human / AI Agent switch and an agent step (instruction,
working branch with datalist, context note, task-memory box, inline P3 pre-checks) that sends AssignTask and handles the 202 run.
Agent -> human is locked while a run is active, with "Cancel the agent run first." and a link that focuses the run panel's Cancel.
A new run panel shows the latest pipeline run (Planner / Implementer / Reviewer chips, "Review n/3", elapsed, tokens vs budget,
Cancel, expandable stage outputs, escalation / failure text, the missing-context question). It polls per C27 and refreshes the
page once when the run ends. The proposal view has the plan, files with kinds and +/- counts, an in-house diff viewer, "Download
patch" and the copyable `git apply` command. A "Task memory" section shows summaries and the hand-over history and has "Add note".
The board chip follows C26. Activity copy covers the three new types and `followUp`. lint, typecheck, build and the colour grep
are green.

## Files

- `web/src/lib/api/types.ts`: pipeline / memory types (`AgentRunStage` + details, `ChangeProposal`, `ProposalFile`,
  `TaskSummary`, `AddTaskSummaryRequest`, enums), `AgentRun` (`profile`, `nextStage`, `baseCommit`, `branch`, typed `stages`),
  `BoardActiveRun` (`nextStage`, `reviewCycles`), `AssignTaskRequest` (agent assignee, `instruction`), the three `ActivityType`s.
- `web/src/lib/api/pipeline.ts` (new, pure): `stageChipLabel`, `reviewLabel`, `describePipelineStages`,
  `missingContextQuestion`, `patchFileName`, `gitApplyCommand`, `parseUnifiedDiff`, `handoverBlockers`, `SUMMARY_OUTCOME_TONE`.
- `web/src/lib/api/agents.ts`: `getAgentRunProposal`, `downloadProposalPatch`, `saveProposalPatch`, `listTaskSummaries`,
  `addTaskSummary`, `handOverToAgent`; hooks `useTaskSummaries`, `useAgentRunProposal`, `useAddTaskSummary`,
  `useHandOverToAgent`; keys `proposal`, `summaries` under the task prefix.
- `web/src/lib/activity.ts`: `AgentStageCompleted`, `AgentHandover`, `SummaryAdded`; `followUpText` ("not applied: ..."); pipeline
  `reviewCycles` on `AgentRunFinished`.
- `web/src/components/task/`: `AssigneeControl.tsx` (TargetSwitch, AgentForm, lock while a run is active), `AgentRunPanel.tsx`,
  `ProposalView.tsx`, `DiffViewer.tsx`, `TaskMemorySection.tsx`, `AddNoteDialog.tsx` (all new except AssigneeControl).
- `web/src/components/board/model.ts`: `activeRunChip` delegates to `stageChipLabel`.
- `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx`: mounts `AgentRunPanel` and `TaskMemorySection`. The
  `ReassignmentHistory` there is replaced by the memory section (DECISION 1).
- `docs/design/components.md` (5 rows), `docs/adr/0133-web-agent-handover-run-panel-proposal-and-memory.md`, this report.

## Decisions implemented (P/C ids)

P10 (dialog 05, run panel, proposal view, memory section, board), C20 (run / stage / proposal / summary shapes consumed), C21 (patch
filename fallback, blob download, `git apply` command), C26 (board chip wording), C27 (2 s `refetchInterval`, false on terminal,
one invalidation of task / summaries / proposal / activity / runs / board on the terminal edge), C14 / C16 (activity copy,
`followUp`), P3 / C13 (pre-check order shown inline; Agent -> human refusal mirrored in the UI).

## Tests added

None in `web/`: the repo has no unit-test runner for web code. Its pure tests are Playwright "logic" specs in `web/e2e/**`, which
WS5 owns. The helpers below are pure (no React, no DOM, never throw) and were spot-checked with Node in a scratch script (not
committed): CRLF, `\ No newline`, `/dev/null` create, and a removed `--- ` line inside a hunk. **WS5 must cover these:**

- **Diff parsing**: `parseUnifiedDiff` (`lib/api/pipeline.ts`). Modify / Create (`--- /dev/null`) / Delete (`+++ /dev/null`),
  line numbers, `\ No newline at end of file` as `note`, CRLF dropped, `diff --git` / `index` lines skipped, a `--- x` removed
  line inside a hunk not taken as a new file, empty / non-string input -> `[]`.
- **Stage chip label**: `stageChipLabel` (+ `activeRunChip` in `components/board/model.ts`). Queued -> "Queued", analyst Running ->
  "Analysing…", pipeline Planner / Implementer / Reviewer -> "Planning" / "Implementing" / "Reviewing n/3" (n = reviewCycles + 1,
  capped at 3), unknown next stage -> "Running…", terminal / null -> undefined. Also `describePipelineStages` (done / running /
  pending / blocked per stage; bounce while active -> pending "bounced"; stopped run -> blocked) and `reviewLabel`.
- **Patch filename**: `patchFileName` / `gitApplyCommand`. `("TP-12", "1A2B3C4D-…")` -> `TP-12-run-1a2b3c4d.diff`, hyphens
  skipped, lower case, blank key -> `task`.
- **Activity copy for the three new types**: `describeActivity` for `AgentStageCompleted` ("completed the reviewer stage, cycle 2
  (bounced the change back)", tokens exposed), `AgentHandover` ("handed this to AI Agent on branch tp-1: “…”"), `SummaryAdded`
  ("added a run summary (completed)" / "added a note to the task memory (partial)"), plus `followUpText` on `AgentRunFinished`
  ("; not applied: the task is blocked", unknown code shown as is). The existing "all 15 ActivityTypes" test should grow to 19.
- `handoverBlockers`: server order, and unknown (undefined) inputs never reported.

## ADRs written

- 0133 Web: agent hand-over, run panel, proposal diff and task memory. Accepted.

## Figma

MCP signed in. `create_session`, then `get_design_context` on 05 `2:445` (code + screenshot) and `get_screenshot` on 04 `2:257`.
Board hi-fi `15:293` and components `8:292` were read from `docs/design/figma/*.png` (already in the repo, same frames).
Deviations:

- 2:445: the dialog keeps the shared `Dialog` width (448px, not 600px; `common/Dialog` is not owned). A Context note field is
  added (P10 requires it). The "Context (required) — task memory" box shows summary count, last summary headline and hand-over
  count (no checkpoints: 501). The segmented control is a native radio group. The pre-check list is code-only.
- 2:257: Architect and Tester chips are omitted (Minimal profile, C3). "View plan" / "View patch proposal" are replaced by
  expandable stage outputs and the inline proposal. The Comments / Task memory / Activity tab strip and the side "Task memory"
  card are not built: memory is a main-column section.
- 15:293: the chip wording follows C26 ("Reviewing 2/3", not "Reviewer · 2/3"). "Patch ready" (TP-08 in Review) is not drawn
  because the board card has no proposal field.

## Verification (after the last edit)

| Command | Result |
|---|---|
| `web/`: `npm ci` | ok (worktree had no `node_modules`; lockfile unchanged) |
| `web/`: `npm run lint` | green, 0 problems |
| `web/`: `npm run typecheck` | green |
| `web/`: `npm run build` | green (Next 16.4.6, 11 routes) |
| raw-colour / arbitrary-value grep over the 12 touched `.ts`/`.tsx` files (`#hex`, `rgb(`/`hsl(`/`oklch(`, `xx-[...]`) | 0 hits |
| `src/`: dotnet build / format / test | NOT RUN: no backend file touched on this branch |
| Playwright suite | NOT RUN: `web/e2e/**` is WS5's; needs the compose stack. Expected breakages are listed below |

## DECISION items

1. `page.tsx` (route file, not listed for any workstream) is edited only to mount the two new sections. Its
   `ReassignmentHistory` moved into `TaskMemorySection` as a sub-section that keeps the "Reassignment history" heading and region
   name, so `task-detail-edit.spec.ts` keeps finding it. Rejected: mounting the panel from inside `RefinementSection` (hidden
   coupling).
2. The 202 hand-over uses its own client call `handOverToAgent` (body `AgentRun`, no ETag) instead of `assignTask`, which parses a
   Task. Rejected: one call with a status-dependent union type.
3. The provider pre-check reuses `ListRefinementRounds.analyst.reason === Agents.ProviderNotConfigured`; members cannot read
   GetAiProvider. When the analyst reports an earlier blocker (archived), the provider stays unknown and the server's 409 decides.
4. The repository pre-check reads the project's `hasRepository` and the link's `syncStatus` / `lastSyncedAt`. A load error is
   "unknown", not a blocker.
5. While a pre-check fails, the submit button stays focusable with `aria-disabled` and points to the reasons (2.7 D7 pattern).
6. The Human / AI Agent switch defaults to Human, so the existing human flows and their tests are unchanged. `AssigneePicker`
   (common, not owned) still lists the agent as disabled; the agent is chosen through the switch.
7. On a first assignment to the agent, the context note is optional and is omitted when empty (the server defaults it to "First
   assignment").
8. Run panel shows the newest Pipeline run of `ListTaskAgentRuns` (one page of 20, as 3.6). The proposal is fetched only when
   `hasProposal`, with no retry on a final 4xx.
9. Proposal and summaries query keys sit under `["task", id]`, so the 3.6 `invalidateAfterRun` (task prefix + board) covers C27's
   list without a second invalidation path.
10. Stage chip states: a reviewer Bounce on an active run is "pending · bounced" (the implementer reworks); on a terminal run Bounce
    / Blocked / MissingContext are "blocked", and the stage that was next when a Failed / Escalated run stopped is "blocked ·
    stopped".
11. Board chip without a known next stage on a Running pipeline reads "Running…" (keeps the 3.6 wording).
12. The diff viewer adds Home / End to the arrow and j / k navigation. Keys act only while a file header has focus, so j / k never
    take typing from other fields. Added and removed lines also carry sr-only "added:" / "removed:" text.
13. `followUp` codes map to words for Tasks.Blocked / InvalidTransition / SameAssignee / TaskClosed. Any other code is shown
    verbatim, since it is a fixed server code and never model text.
14. Model output (plan, notes, rationale, questions, diff, summary bodies) is rendered as plain text only.

## Requests for changes outside owned files

- **WS5 (`web/e2e/**`)**:
  - `smoke.spec.ts:79` expects "Reassign" disabled on the seeded agent-assigned task. Agent -> human is now allowed when no run is
    active (P3), so the button is enabled. Update it to expect enabled, or `aria-disabled` + "Cancel the agent run first" while a
    run is active.
  - `logic.spec.ts` "all 15 ActivityTypes": extend to 19 with the three new cases above.
  - Add the logic tests listed under "Tests added". UI E2E locators: switch "AI Agent" (radio, group "New assignee"), fields
    "Instruction for the AI Agent", "Working branch", "Context note", submit "Reassign to AI Agent" / "Assign to AI Agent", region
    "Agent run" with list "Pipeline stages", button "Cancel run" (`#agent-run-cancel`), region "Change proposal", button "Download
    patch", group "Diff of the proposal for TP-n", region "Task memory", button "Add note", dialog "Add a note to TP-n".
- **Lead**: `docs/adr/README.md` index line for 0133.
- **Lead / design (optional)**: a wider `Dialog` size for dialog 05 (600px in Figma) would need a `size` prop on `common/Dialog`.
  A proposal flag on `TaskCard` would allow the Figma "Patch ready" chip.
