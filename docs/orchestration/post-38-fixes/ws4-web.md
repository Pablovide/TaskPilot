# WS4 - Web: collapsible task detail, attachments, retries, picker, dialogs, transitions (agent: Claude Code)

Read `docs/orchestration/post-38-fixes/shared-rules.md` first (part of this brief), then `contract.md` (F1, F2 UI, F3 UI, F4 UI,
F5, F7 UI, C2, C19, C22) and `docs/ui-design-system.md`, `docs/design/components.md`. Work in the worktree Orca gave you
(branched from `feat/post-38-fixes` after WS0 was integrated: `docs/api/**` already holds the final contract; the backend for
RemoveAttachment, RetryAgentRun, analyst retry mode and Move changes is being built in parallel by WS1-WS3 and arrives before you
are integrated). ADR: 0143.

## You OWN (exclusive)

- `web/src/components/task/**`, `web/src/components/common/AssigneePicker.tsx`, `web/src/components/board/**`,
  `web/src/lib/board/transitions.ts`, `web/src/lib/api/**` (types + client for the new operations and fields),
  `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx`, a new `web/src/components/common/CollapsibleSection.tsx`,
  `web/src/app/dev/components/page.tsx` (component gallery rows), any hook under `web/src/lib/**` the task page uses.
  (`RefinementSection.tsx`: WS1 may touch it only for an F6 rendering guard; merge on top of theirs if both changed.)
- `docs/design/components.md` rows, ADR 0143, `docs/orchestration/post-38-fixes/ws4-report.md`.
NOT yours: `web/e2e/**` (WS5b writes the specs; list the test ids / aria names you introduce in the report for them),
`web/package.json`, `globals.css @theme`.

## Work

1. **CollapsibleSection (F1, C22).** Code-only, tokens only: header `<button aria-expanded aria-controls>` with chevron, title and
   hint ("Comments (12)", "Activity (34)", "Agent run · Reviewing 2/3"), Enter/Space operable, content not rendered when
   collapsed. State in localStorage `taskpilot.section.<userId>.<sectionId>` (try/catch, defaults on failure). Defaults per F1.
   Agent-run polling stays in the hook, rendered or not. Deep link to a comment expands Comments.
2. **Task detail layout (F1, F2).** All nine sections collapsible; Attachments moved to the main column under Description; Links
   stay in the side panel. Figma `FdNbFTbitQzgb2yh0j5qzQ` task detail `2:257`, dialog 05 `2:445` as layout reference (Figma is not
   updated: DECISION lines where you depart; if the Figma MCP is not signed in, record NOT RUN).
3. **Attachment remove (F2).** Remove button per attachment (accessible name "Remove <file name>"), confirmation dialog,
   If-Match from the task version, live-region message, list + activity refetched; 404/412 handled like the other writes.
4. **Transitions (F3, C2).** Client mirror `transitions.ts` = C2 table; Done cards draggable to ToDo/Backlog; drop zones and
   MoveMenu offer every allowed target; Backlog -> ToDo asks a score only when the task has none; 409 `Tasks.AgentRunActive`
   shows "Cancel the agent run first".
5. **Retries (F4).** Agent run panel: "Retry" for a terminal Pipeline run that is the task's latest run and the task is assigned
   to the agent, optional "Additional instruction" textarea (<= 4000), disabled with the reason when a pre-check would fail
   (human-set block, not latest, active run, not assigned to agent); shows `failureDetail` and the escalation kind/reason for a
   terminal run (F8a). Refinement section: "Run analyst again" (QueueAnalystRun `{ mode: "retry" }`) on Backlog tasks with at
   least one round and no active run, disabled with reason otherwise.
6. **Picker (F5).** Remove the disabled "AI Agent — available in a later iteration" option and its dead code/copy everywhere.
7. **Dialogs (F7).** Remove the context note textbox from the human reassign dialog and from dialog 05; the agent step keeps
   instruction + working branch; requests no longer send `contextNote`.
8. **Activity (C19).** `AttachmentRemoved` and `AgentRunRetried` rendered in the timeline; ActivityTypes list = 21.
9. **ADR 0143** "Collapsible task detail sections and attachments in the main column".

## Tests

The web has no unit runner beyond Playwright's `logic.spec.ts` (owned by WS5b). Keep pure helpers (section defaults, transition
mirror, retry-disabled reason) in plain modules with exported functions and list them in the report so WS5b tests them by name:
- `sectionDefaults(sectionId, context)`; `allowedTargets(from)` / `canDrop(from, to)`; `retryDisabledReason(run, task, user)`;
  `analystRetryDisabledReason(task, rounds, activeRun)`.
Required checks: `npm run lint`, `npm run typecheck`, `npm run build`, raw-colour / arbitrary-value grep zero in touched files.
