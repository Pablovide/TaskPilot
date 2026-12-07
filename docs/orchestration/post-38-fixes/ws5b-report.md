# WS5b report - E2E specs and screenshots

## Summary

Every spec named in the brief is added, the assertions the batch alters are updated and the five screenshots are taken. The suite
is green against the stack at d3a3034 (e2e override, `--profile ai`) after one rerun of a focus flake. No product defect found;
no `test.fixme`. The live pipeline specs were not run.

## Files

`web/e2e/`: support, logic, api-attachments-links, api-kanban, api-analyst, api-pipeline, board, task-detail-edit,
agent-handover-ui, analyst-ui, task-attachments-links, screens, pipeline-live (`.ts` / `.spec.ts`).
`docs/orchestration/post-38-fixes/screens/`: task-detail-expanded, task-detail-collapsed, agent-run-retry,
refinement-run-again, board-done-dragged-back.

## Decisions implemented (F/C ids)

Tests for F1-F8 (C2-C6, C9-C12, C15, C17, C19, C22, C23).

## Tests added

- logic: transitions mirror C2 table; Done drags to ToDo and Backlog only; section defaults per F1; retryDisabledReason cases;
  analystRetryDisabledReason cases; activity cases for AttachmentRemoved and AgentRunRetried
- api-attachments-links: RemoveAttachment 204 then 404; needs If-Match (428) and fresh version (412); records AttachmentRemoved
- api-kanban: every new move pair succeeds; Done reopen clears resolvedAt; Backlog to ToDo without score keeps existing score;
  move refused with AgentRunActive while a run is active; blocked task can move back to ToDo and Backlog
- api-analyst: both F6 regressions; retry after Ready; retry supersedes an open round; retry beyond MaxManualRounds is 409
- api-pipeline: retry after escalation; refused with human-set block; refused for a non-latest run; instruction in task memory;
  failureDetail; whole-file edit; assign to agent without note; human reassign without note
- UI: collapsible sections by keyboard; persisted state; comment deep link; remove attachment; drag Done to ToDo; drag Doing to
  Backlog; retry button with instruction; run analyst again; no AI Agent option; no context note textbox
- screens: four post-3.8 screenshot tests (five pictures)
- pipeline-live: F8 samples S, M, L on `octocat/Spoon-Knife`, each attached to the test output (opt-in)

## Existing assertions changed

| Spec | Change | Reason |
|---|---|---|
| logic | Doing/Review -> ToDo and Done -> ToDo/Backlog valid; Done -> Doing/Review "not allowed"; 8 pairs -> 12 | C2 |
| logic | ActivityTypes 19 -> 21 | C19 |
| api-kanban | "Done is terminal" now refuses only Doing and Review | F3 |
| board | Done card is draggable | F3 |
| task-detail-edit | disabled "AI Agent" option assertion removed | F5 |
| task-detail-edit | no note textbox, submit not disabled by an empty note; history checked for Grace | F7 |
| agent-handover-ui, screens | context note no longer filled | F7 |
| task-detail-edit, agent-handover-ui, screens | sections expanded before reading them | F1 |
| task-attachments-links, screens | attachments located by the "Attachments" region; drop target is its inner box | F1, F2 |

## ADRs written or superseded

None.

## Verification

The suite was run in the foreground in three file groups (one run exceeds the 10 minute command limit); together they cover
every file under `web/e2e`.

| Command | Result |
|---|---|
| playwright: admin*, analyst-live, analyst-logic, api-admin, api-ai-provider, api-repository, logic, pipeline-live, project-settings, smoke, stub tests | 180 passed, 26 skipped, 1 failed (below) |
| playwright: project-settings again | 6 passed |
| playwright: agent-handover-ui, analyst-ui, api-analyst, api-attachments-links, api-kanban, api-pipeline | 81 passed, 1 skipped |
| playwright: board, task-detail-edit, task-attachments-links, screens | 44 passed |
| `npm run lint`, `npm run typecheck` (`tsc --noEmit`) | pass |
| live pipeline specs (`E2E_PIPELINE_LIVE=1`) | NOT RUN (the lead runs the live smoke) |
| AI provider specs needing `E2E_AI=1` | skipped, not enabled |
| `npm run build`, `dotnet` build / format / test | NOT RUN: no product file changed |

Flakes seen: `project-settings` "link by keyboard ..." failed once on `toBeFocused` (passed before and after);
`smoke` "wrong password" timed out once waiting for the login response (passed on the next runs).

## Defects found

None. Observation, not marked as a defect: in `refinement-run-again.png` the text "Answer the open questions first." (the reason
of "Ask analyst") sits right after the enabled "Run analyst again" button and can be read as belonging to it.

## DECISION items

- F6 late-run E2E: C4 refuses a Move while a run is active and confirming a score does not promote, so no API call can take the
  task out of Backlog during the call. The test asserts the 409 and then sets the status with `sqlcmd` inside the compose SQL
  container (test-only, its own task). Rejected: dropping the E2E, or racing Move against the queue (flaky). It needs the Docker
  CLI and skips without it.
- Screens of earlier batches in `screens.spec.ts` now default to `web/test-results/screens/`. Other specs (agent-handover-ui,
  analyst-ui, admin, project-settings) still write into earlier batches' folders on every run; those changes were reverted, not
  committed. The post-3.8 pictures are rewritten by each run too.
- The post-3.8 pictures are viewport shots at 1440x900, so the expanded task detail is cut below Comments.
- Two cards my first kanban test runs left blocked on the seeded "TaskPilot Platform" board were unblocked through the API
  (they broke the smoke filter count); the test now unblocks its card.

## Requests for changes outside owned files

None.
