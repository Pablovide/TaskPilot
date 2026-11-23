# ADR 0088 - Activity entry data schema v1

- Status: Accepted
- Date: 2026-11-23
- Implements: A4, C5, C6, C8 of task 3.4 (`docs/orchestration/attachments-activity/contract.md`)
- Relates to: [0086](0086-in-process-domain-event-dispatching.md), [0018](0018-domain-events-then-in-process-handlers.md)

## Context

`ActivityEntry.Data` was opaque text. The timeline (task 3.4) needs to render sentences ("moved TP-12 from ToDo to Doing", "uploaded
design.pdf") from it, and two workstreams work in parallel: handlers write it and the web parses it. They need one fixed, versioned
shape, and it must never leak private content.

## Decision

- `Data` is a compact JSON object with `"v": 1` first, camelCase, no indentation, optional fields omitted, enums by name, Guids in
  lowercase "D" format. The per-type fields and an example for every `ActivityType` are in [`docs/domain/activity.md`](../domain/activity.md),
  which is binding for the handlers and the web parser.
- Allowed content: ids, status names, the score, the file name and size, the link type, a task key (`TP-n`), field names and a short
  display-name snapshot of a person (`name`). Never: comment bodies, descriptions, titles, block reasons, reassignment notes or
  instructions, file contents, passwords, tokens.
- The block reason is NOT stored (free text written by a person; the task shows the current reason). The display name of a person IS
  stored as a snapshot because the timeline must not need one request per entry (rejected: names resolved at read time, which needs a
  new endpoint or N requests).
- Versioning: unknown properties are ignored, an unknown `type` or `v` renders a generic line, and only additive changes happen inside
  `v: 1`.
- On the wire `ActivityEntry.data` stays `type: string` holding that JSON text (C8): a shipped field does not change shape, and the
  contract description points to the document. Rejected: `type: object` (breaking change, and clients still need per-type parsing).
- `ActivityType` grows by appending explicit integers 10-14 (`DetailsEdited`, `CommentEdited`, `AttachmentAdded`, `LinkAdded`,
  `LinkRemoved`); 0-9 never change (asserted by a test). Because the enum is stored as `tinyint` with a CHECK constraint generated
  from it, the new values need a migration (done by the lead, not by this ADR's workstream).
- Agent types 7-9 stay reserved for tasks 3.6 and 3.7, which add their rows to the same document.

## Consequences

- WS1 and WS3 can work without talking to each other; the document is the contract between them.
- `nvarchar(max)` holds any entry; entries are far under 1 KB, so no size rule is needed.
- A display name that later changes is not rewritten in old entries (the snapshot is the name at the time).
