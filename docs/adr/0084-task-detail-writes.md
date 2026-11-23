# ADR 0084 - Task detail writes: in-place edit with ETag, comment rules, human assignment, block

- Status: Accepted
- Date: 2026-11-19
- Implements: [0039](0039-optimistic-concurrency-etag-if-match.md), [0080](0080-client-write-path-etag-and-optimistic-board-move.md)
- Relates to: ADR 0016, 0017, 0054 (tokens only)

## Context

Task 3.3 makes the task detail page (screen 04) writable. The page already read the task, its comments and activity; the controls were
disabled placeholders. The API needs `If-Match` on UpdateTask, AssignTask, BlockTask, UnblockTask and EditComment (the task ETag), and
none on AddComment.

## Decision

- **In-place edit.** One "Edit" button turns the title into a field and the description into a textarea with Save / Cancel; Escape
  cancels and focus returns to Edit. Save sends a merge patch with only the changed fields (an emptied description is `null`) and
  `If-Match` = `task.etag`. No change = no request. Title 1-200 is pre-validated only for feedback; the server stays the authority and
  its 400 field errors show next to the field.
- **412 recovery.** The mutation hook refetches the task; the drafts live in component state, so the user's text is kept. The F8
  sentence shows inline and Save again uses the new ETag. Nothing is merged for the user.
- **Comments.** The composer posts AddComment (no If-Match). Reply is offered on top-level comments and sends `replyTo`; replies render
  one level deep (a reply to a reply is grouped under its top-level ancestor). Edit is offered only when the comment's author is a
  Human whose `userId` equals the signed-in user's id; agent comments and other members' comments never get it. EditComment sends the
  task ETag; because comment writes bump the task version, the hooks wait for the task refetch before the mutation settles. "edited"
  shows when `editedAt` is set. No deletion.
- **Assignment is human-only.** Unassigned: "Assign" opens a dialog with the assignee picker (AssignTask with the assignee only).
  Assigned to a human: "Reassign" opens "Reassign TP-n" with the picker (current assignee excluded), working branch (the task's branch
  or `tp-<number>-<slug>`, editable) and a mandatory context note; all three are sent. Assigned to the agent: Reassign is disabled with
  "Available in a later iteration" (the backend answers 501). The AI Agent option stays disabled in the picker.
- **Block.** "Flag as blocked" opens a dialog with a mandatory reason (BlockTask); a blocked task shows the reason in the banner, a
  danger "Blocked" badge and a "Clear block" button (UnblockTask, no confirmation: it is cheap and reversible).
- **Errors.** Every mutation error goes through `describeWriteError`; dialogs and forms stay open and show the message; a 404 shows a
  status message and navigates to `/projects`.

## Consequences

- Concurrent edits are never silently overwritten and never lose typed text.
- Link, upload, refinement, agent runs and agent assignment stay disabled until their iterations.
