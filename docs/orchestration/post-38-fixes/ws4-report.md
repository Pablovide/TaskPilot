# WS4 report - Web

## Summary

Collapsible task sections, attachments in the main column with removal, the C2 transition mirror (Done cards draggable), both
manual retries, a humans-only picker, dialogs without the context note, the two new activity types and ADR 0143.
Typecheck, lint, build and the style grep pass. Nothing was exercised in a browser against a backend: the new operations arrive
with WS1-WS3, and the UI specs are WS5b's. Seven assertions in `logic.spec.ts` now fail as expected (listed below).

## Files

- New: `web/src/components/common/CollapsibleSection.tsx`, `web/src/components/task/RetryRun.tsx`, `web/src/lib/sections.ts`,
  `web/src/lib/api/retry.ts`, `docs/adr/0143-collapsible-task-sections-and-attachments-main-column.md`
- Changed: task detail page; `components/task/{ActivityTimeline,AgentRunPanel,AssigneeControl,AttachmentsSection,CommentsSection,
  LinksSection,ProposalView,RefinementSection,TaskMemorySection}`; `components/common/AssigneePicker`;
  `components/board/{Board,BoardCard}`; `lib/{activity.ts,board/transitions.ts}`;
  `lib/api/{agents,analyst,client,problem,taskMutations,types}.ts`; `app/dev/components/page.tsx`; `docs/design/components.md`

## Decisions implemented (F/C ids)

F1/C22, F2 (UI), F3/C2/C3 (UI), F4/C9/C10 (UI), F5, F7 (UI), F8a/C15 (panel), C19. WS0's WS4 request (`blocked.setByAgent`,
`trigger`, `retryOf`, `failureDetail`, nullable `contextNote`, activity types 19-20) is done.

## Reproduction and root cause

Not applicable (WS1, WS2).

## Tests added (each one named)

None: `web/e2e/**` is WS5b's. Pure helpers to test:

- `sectionDefaults(sectionId, context)`, `isCountSection`, `sectionStorageKey` (`web/src/lib/sections.ts`)
- `allowedTargets(from)`, `canDrop(card, to)` (`web/src/lib/board/transitions.ts`)
- `retryDisabledReason(run, task, user, context)`, `isRetryableRun`, `analystRetryDisabledReason(task, rounds, activeRun,
  availabilityReason)` (`web/src/lib/api/retry.ts`)
- `describeActivity` for `AttachmentRemoved` and `AgentRunRetried`; `describeWriteError` for 409 `Tasks.AgentRunActive`

### Names for the UI specs

- Section toggle: button inside the level 2 heading, with `aria-expanded`; the region is named by the title only: "Description",
  "Attachments", "Refinement", "Agent run", "Change proposal", "Task memory", "Comments", "Activity", "Links". The wrapper has
  `data-section="<sectionId>"`. localStorage `taskpilot.section.<userId>.<sectionId>` = `1` / `0`.
- Attachments: button "Remove <file name>", dialog "Remove attachment" with confirm button "Remove attachment", status
  "Removed <file name>".
- Agent run: textbox "Additional instruction", button "Retry" (`aria-disabled` + reason), texts "Escalated: <kind>",
  "Reason: …", "Detail: …".
- Refinement: button "Run analyst again" (`aria-disabled`, reason prefixed "Run again: ").
- Move refused by an active run: "Cancel the agent run first."

### Existing specs these changes alter (WS5b)

- `logic.spec.ts`: "Doing -> ToDo", "Review -> ToDo", "Done -> Backlog", "Done -> ToDo" are now valid; "Done -> Doing" and
  "Done -> Review" now answer `REASON_NOT_ALLOWED`; "exactly the 8 ForDrag pairs" is now 12 pairs (C2).
- `board.spec.ts`: Done cards are draggable and have a "Move to…" menu.
- `task-attachments-links.spec.ts`, `screens.spec.ts`: attachments are no longer inside "Task details".
- `agent-handover-ui.spec.ts`, `screens.spec.ts`, `task-detail-edit.spec.ts`: no "Context note" textbox.
- Any spec reading Comments, Activity, Links or Task memory with more than 3 entries, a finished agent run, or Refinement outside
  Backlog must expand the section first.
- Any spec asserting the disabled "AI Agent" option in the picker.

## ADRs written or superseded

0143 (Accepted). Index row for `docs/adr/README.md`:

- 0143 Collapsible task detail sections and attachments in the main column (Accepted)

## Verification

| Command | Result |
|---|---|
| `npm ci` | ok (lockfile unchanged) |
| `npm run typecheck` | pass |
| `npm run lint` | pass |
| `npm run build` | pass |
| raw-colour / arbitrary-value grep on touched `.ts` / `.tsx` | zero matches |
| `logic.spec.ts` + `analyst-logic.spec.ts` (temporary config without global setup, removed) | 129 passed, 7 failed (expected, above) |
| `playwright test` with the repo config | NOT RUN: global setup login answered 400 on the stack listening locally |
| `dotnet` build / format / test | NOT RUN: no .NET file changed |
| Browser check of the screens | NOT RUN: backend for the new operations not in this branch |
| Figma | task detail `2:257` read as screenshot; dialog `2:445` NOT RUN (only a field is removed) |

## DECISION items

- Section defaults are latched so a section never collapses under the user; a stored choice wins (alternative: live defaults).
- Deep links, "Answer in refinement" and "Go to Cancel run" open a section without changing the stored choice.
- The change proposal is its own section, outside Agent run (nested, a finished run's collapse would hide it).
- A finished run starts collapsed as F1 says; its header shows the status (alternative: open Failed / Escalated runs).
- Files can be dropped on Attachments only while it is expanded.
- 404 `Tasks.AttachmentNotFound` on removal closes the dialog with "already removed" instead of leaving for the projects page.
- `canDrop` keeps its `(card, to)` signature (existing callers and specs); `REASON_DONE` now reads "Done tasks cannot be
  reordered" and a card's own column is never painted as refused.
- `retryDisabledReason` takes a fourth `context` argument (runs, archived, provider, repository): "not latest" and "active run"
  cannot be told from `(run, task, user)`.
- The total analyst round cap is not on the wire, so "Run analyst again" leaves it to the server's 409.
- 409 `Tasks.AgentRunActive` reads "Cancel the agent run first." for every write, not only moves.
- WS1 request 1: a Cancelled analyst run shows its reason ("Task left Backlog.").
- WS1 request 2: the Refinement header drops the "/max" once a retry happened or the total passed it.
- WS1 request 3: "Run analyst again" ignores `canQueue`; a 409 `Refinement.MaxRoundsReached` shows the server message.
- WS1 request 4: answer boxes are shown only on Backlog tasks (already so; unchanged).
- Figma departures: attachments in the main column, collapsible blocks instead of the tab strip (ADR 0143).

## Requests for changes outside owned files

- Lead: the ADR index row above.
- WS5b: the spec updates and new tests above.
