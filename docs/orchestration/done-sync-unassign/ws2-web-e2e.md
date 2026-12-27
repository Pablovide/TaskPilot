# WS2 - Fixed shell, optimistic unassign, E2E (agent: Claude Code)

Read `docs/orchestration/done-sync-unassign/shared-rules.md` and `contract.md` first; both are part of this brief. Then `ws0-report.md`,
`docs/ui-design-system.md`, `docs/design/components.md`. ADR: 0161, only if S5 changes a documented layout rule.

## You OWN

`web/src/lib/board/cache.ts`, `web/src/components/board/**`, `web/src/components/task/**`, `web/src/components/shell/**`,
`web/src/app/(app)/**`, `web/src/app/layout.tsx`, `web/e2e/**` (not the stub), `docs/design/components.md`,
`docs/orchestration/done-sync-unassign/screens/**`, `ws2-report.md`.

## Stack

The lead runs it on http://localhost:3000 (web) and :8080 (api). To see your web changes, run a local production build of your
worktree on another port against the same api (check how `web` proxies `/api`; `BASE_URL` selects the target of Playwright), or
rebuild only the `web` service. `lead-notes.md` in this folder has the environment variables, the baseline of the suite and the
lead's S5 reproduction.

## Part A - S5, start now (independent of WS1)

1. Reproduce as S5 says, on the base code, at both viewports and on the four pages, and record in the report which element scrolls,
   where the sidebar ends and the exact elements that extend the document. C10 is a hypothesis: confirm or refute it with
   measurements.
2. Write `web/e2e/shell-scroll.spec.ts` first and record its failure on the base code. Then fix the shell once.
3. Check every side effect S5 lists. Nothing scrolls the document at 1280 or 1440. The board columns keep their scroll, dnd still
   works, the portalled Move menu and toasts still overlay, `/login` is unchanged.
4. components.md: one line with the shell scrolling rule.

## Part B - S2 in the web

`moveCardInBoard` clears the assignee when the target is Backlog or ToDo and the column changes (a reorder keeps it); rollback on error
as today. Card and detail render Unassigned. Score dialog sentence (C11). After a move back the detail page shows no assignee without a
reload. No timeline line (C2: BLOCKED).

Commit A and B, then send your coordinator a short status message with
`orca orchestration send` (type status) that A and B are committed, and go on with everything of Part C that does not need WS1.

## Part C - specs that need the integrated backend

The lead integrates WS1, rebuilds the stack and tells you. If WS1 is not there when you have nothing left to do, end your turn with
`worker_done` for A and B and say that C is open: the lead sends you a follow-up.

- `api-done-sync-unassign.spec.ts`: `Review to Done queues a sync that succeeds`, `two quick Done moves produce one sync` (C12),
  `Done without a repository works and syncs nothing`, `reopening a Done task queues no sync`, `every move into Backlog or ToDo unassigns
  the task` (each pair, incl. promotion and reopen), `missing context hands the task back to the delegator` (existing stub scenario).
- UI: `dragging an assigned card to ToDo shows Unassigned at once and after reload`, `a failed move puts the assignee back`,
  `dragging the unassigned card to Doing opens the assign dialog`, `score dialog says the assignee will be removed`. In logic.spec.ts:
  `moveCardInBoard clears the assignee into Backlog and ToDo only`.
- `shell-scroll.spec.ts` as S4 says, including the activity -> comment anchor.
- Screenshots 1440x900: `card-unassigned.png`, `task-detail-scrolled.png`. (The timeline screenshot is BLOCKED, C2.)
- Update the existing assertions that expected the assignee to survive; list each. Do not commit regenerated screenshots of other batches.
- The whole suite green. Product defects outside your files: do not fix them, report them.

## Added after WS0

- `RetryAgentRun` now answers 409 `Tasks.AgentNotAssigned` when the agent's task was moved back to ToDo or Backlog (it is unassigned).
  Check that the run panel disables Retry with its reason for that task instead of offering it; `retryDisabledReason` has the case.
