# WS2 report - Task detail writes

Branch `Pablovide/feat-kanban-frontend-ws2`. Code commit `cd91fcc`; last commit: see `git log -1` (the docs commit follows it).

## Summary

The task detail page is writable: in-place title/description edit with ETag and 412 recovery, comment composer, replies, own-comment
edit, assign / reassign to a human, flag as blocked / clear block. Lint, typecheck, build pass; zero raw colours / arbitrary values.
Figma: NOT RUN (C1). Self-test against the compose stack (C11) and Playwright: NOT RUN, so the behaviour is compile-checked only.

## Files

- `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx` (new `TaskDetail` view component, uses the pieces below).
- `web/src/components/task/`: `TaskEditor.tsx` (`useTaskEdit`, `TaskTitleField`, `DescriptionEditor`), `CommentsSection.tsx`,
  `AssigneeControl.tsx` (Assign / Reassign dialogs, `suggestBranch`), `BlockControl.tsx`, `Textarea.tsx` (code-only, like `ui/Input`),
  `useWriteFeedback.ts` (describeWriteError + 404 redirect).
- `web/src/components/ui/Comment.tsx`: optional `actions` slot (backward compatible).
- `docs/adr/0084-task-detail-writes.md`, this report.

## Decisions implemented

F1 (disabled: Link task, Upload, AI Agent; no delete), F6, F7, F8, F10, C2, C10, C13.

## Tests added

None (C6/C11). WS3 covers `task-detail-edit.spec.ts`.

## Verification

| Command (from `web/`) | Result |
| --- | --- |
| `npm ci` | OK |
| `npm run lint` | pass |
| `npm run typecheck` | pass |
| `npm run build` | pass |
| grep `#hex`, `rgb(`, `hsl(`, `-\[` in touched files | 0 hits |
| compose / Playwright / self-test / Figma | NOT RUN |

## UI contract for WS3 (texts, roles, calls)

Scope each query: "Edit" exists on the description AND on own comments; use `within` the Description section / the comment `article`.

| Control | Role + accessible name | Call |
| --- | --- | --- |
| Edit task | button "Edit" (Description section) | none |
| Title / description | textbox "Title"; textbox "Description" (form `task-edit-form`) | |
| Save / Cancel | buttons "Save" / "Cancel" ("Saving…" while pending) | UpdateTask `PATCH tasks/{id}`, `Content-Type: application/merge-patch+json`, `If-Match: <task etag>`, body only changed fields |
| 412 | role=alert "This task changed since you opened it. Review the latest version and try again." (inputs keep text) | |
| Title error | text "Title must be 1 to 200 characters." (client) or the server field error | |
| Composer | textbox "Write a comment", button "Comment" (disabled when empty) | AddComment, no If-Match |
| Reply | button "Reply" per top-level comment; textbox "Reply to <author>", buttons "Send reply" / "Cancel"; replies in list "Replies to <author>" | AddComment `{ body, replyTo }` |
| Edit comment | button "Edit" (own human comments only); textbox "Edit comment", buttons "Save" (disabled until changed) / "Cancel" | EditComment, `If-Match: <task etag>`, `{ body }` |
| Assign (unassigned) | button "Assign" -> dialog "Assign TP-n"; combobox "Assignee", option per member; buttons "Cancel" / "Assign" | AssignTask `{ assignee: { kind: "Human", userId } }`, `If-Match` |
| Reassign (human) | button "Reassign" -> dialog "Reassign TP-n"; combobox "Assignee", textbox "Working branch", textbox "Context note", buttons "Cancel" / "Reassign" | AssignTask `{ assignee, workingBranch, contextNote }`, `If-Match` |
| Agent assigned | button "Reassign" disabled, described by "Available in a later iteration" | none |
| Flag | button "Flag as blocked" -> dialog "Flag TP-n as blocked"; textbox "Reason"; buttons "Cancel" / "Flag as blocked" | BlockTask `{ reason }`, `If-Match` |
| Clear | button "Clear block"; banner role=alert "Blocked" + reason; Badge "Blocked" | UnblockTask, `If-Match`, no body |
| Disabled | "+ Link task", "+ Upload" (described by "Available in a later iteration") | none |

Errors: 404 -> status message and `/projects`; network -> "Could not reach the server. Check your connection and try again."

## C13 selectors changed

None removed. The smoke test (`button "Reassign"` disabled) still holds for the seeded agent-assigned task. Changed behaviour: the
"Write a comment" input is now a textarea (same label), "Comment" is enabled when there is text, "Edit" and "Flag as blocked" are
enabled, and an unassigned task shows "Assign" instead of a disabled "Reassign".

## DECISION items

- One Edit button edits title and description together (one If-Match, one patch). Rejected: separate inline edits (two writes racing on one ETag).
- Emptied description is sent as `null`. Rejected: empty string.
- Clear block has no confirmation dialog (cheap, reversible).
- Reply to a reply is grouped under the top-level ancestor; Reply is only offered on top-level comments.
- Comment Save is disabled until the text changes.
- Edit / Reassign stay enabled on Done tasks; the server's 409 is shown. Rejected: duplicating the state machine client-side.
- After a successful block the opener is replaced by "Clear block", so focus is not restored to it (known minor gap).

## Requests for changes outside owned files

None.
