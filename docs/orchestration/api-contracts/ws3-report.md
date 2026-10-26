# WS3 report: board + tasks

## Summary

`docs/api/modules/tasks.yaml` is written as a standalone OpenAPI 3.1 module with 18 operations (board, tasks, moves, promotion, block/unblock, assignee, comments, links, attachments, activity), two flows and four ADRs (0038-0041). It lints clean. No file under `src/` or `web/` was touched. The domain lacks a few commands the brief mentions (title/description edit, model and cost on activity); they are listed as requests, not exposed.

## Files

- `docs/api/modules/tasks.yaml`
- `docs/api/flows/board-move.md`, `docs/api/flows/reassignment.md`
- `docs/adr/0038-commands-not-crud-single-move-endpoint.md` (Accepted), `0039-optimistic-concurrency-etag-if-match.md` (**Proposed**), `0040-assignee-resource-and-agent-handover.md` (Accepted), `0041-board-projection-and-attachment-limits.md` (Accepted)
- `docs/orchestration/api-contracts/ws3-report.md`

## Decisions implemented

| R-id | Where |
|---|---|
| R1 | kebab plural paths, camelCase, PascalCase operationIds, `x-moscow` / `x-domain-command` / `x-authz` / tag on every operation |
| R2 | every 4xx uses `application/problem+json` with the shared Problem; codes listed in each description; 413 and 415 added locally |
| R4 | `x-authz: ProjectAccess` everywhere; inaccessible = 404 |
| R5 | `UpdateTask` (merge patch), single `MoveTask`, action sub-resources (ADR 0038) |
| R6 | `AssignTask` (`instruction` -> 400 `errors.instruction`) (ADR 0040) |
| R7 | `AssignTask` 202 + `Location` + `QueuedAgentRun` |
| R8 | `ETag` on task responses, `If-Match` on field-changing operations, 412/428; Version column exists (`rowversion` on every root), so no request needed (ADR 0039, Proposed) |
| R9 | `GetBoard` unpaginated, five columns; comments and activity use `limit`/`cursor`/`nextCursor` (ADR 0041) |
| R12 | `ListTaskActivity` with `tokenUsage` |
| R13 | `UploadAttachment` multipart, `DownloadAttachment` with `Content-Disposition`, 10 MiB, 413 |

## Operations

| operationId | Method | Path | x-moscow | x-domain-command |
|---|---|---|---|---|
| GetBoard | GET | /projects/{projectId}/board | must | query |
| CreateTask | POST | /projects/{projectId}/tasks | must | TaskItem.Create (+ Project.ReserveTaskNumber) |
| GetTask | GET | /tasks/{taskId} | must | query |
| UpdateTask | PATCH | /tasks/{taskId} | should | TaskItem.Move |
| MoveTask | POST | /tasks/{taskId}/moves | must | TaskTransitions.ForDrag |
| PromoteTask | POST | /tasks/{taskId}/promotion | must | TaskItem.PromoteToToDo |
| BlockTask | POST | /tasks/{taskId}/block | should | TaskItem.FlagBlocked |
| UnblockTask | POST | /tasks/{taskId}/unblock | should | TaskItem.ClearBlock |
| AssignTask | PUT | /tasks/{taskId}/assignee | must | TaskItem.Reassign (or TaskItem.Assign on first assignment) |
| ListComments | GET | /tasks/{taskId}/comments | should | query |
| AddComment | POST | /tasks/{taskId}/comments | should | TaskItem.AddComment |
| EditComment | PATCH | /tasks/{taskId}/comments/{commentId} | could | TaskItem.EditComment |
| AddLink | POST | /tasks/{taskId}/links | could | TaskItem.AddLink |
| RemoveLink | DELETE | /tasks/{taskId}/links/{linkId} | could | TaskItem.RemoveLink |
| ListAttachments | GET | /tasks/{taskId}/attachments | should | query |
| UploadAttachment | POST | /tasks/{taskId}/attachments | should | TaskItem.AddAttachment |
| DownloadAttachment | GET | /tasks/{taskId}/attachments/{attachmentId}/content | should | query |
| ListTaskActivity | GET | /tasks/{taskId}/activity | should | query |

Links and reassignment history are returned inside `GetTask` (no separate list operation).

## Domain commands NOT exposed and why

- `TaskItem.StartDoing`, `SendToReview`, `ReturnToDoing`, `Complete`, `ReturnToBacklog`: exposed only through `MoveTask` (R5).
- `TaskItem.EscalateForMissingContext`: agent-driven (analyst/worker); a human drag never maps to it (ADR 0015). The effect is visible through the task status and the run (agents module).
- `TaskItem.AddCheckpoint`, `TaskItem.AddSummary`: task memory, owned by WS4 (agents module).
- `ActivityEntry.Create`: written only by in-process event handlers; the API only reads activity.
- No domain command exists for: deleting or editing a task's title/description, deleting a comment, deleting an attachment, changing the score by hand, removing a task. Not exposed.

## Lint result

`npx @redocly/cli@latest lint docs/api/modules/tasks.yaml`: valid, 0 errors, 0 warnings. No rule disabled.

## DECISION items

1. ETag is the aggregate `Version`; `If-Match` required on field-changing operations only, not on comments/links/attachments (ADR 0039).
2. `PATCH /tasks/{taskId}` edits `position` only: the domain has no title/description edit command (see request 1).
3. `MoveTask`: `position` optional; when omitted the server appends to the target column (the domain does not recompute position). `CreateTask` appends to Backlog.
4. `AssignTask`: `contextNote` added to R6's body because `Reassign` requires it; first assignment never queues a run and always returns 200 (ADR 0040).
5. Domain `Validation` errors that are really state problems (`Tasks.AssigneeRequired` on `StartDoing`) keep the R2 mapping (400).
6. Attachment limit 10 MiB, 413 with `Tasks.AttachmentTooLarge` although the domain classifies it as Validation (ADR 0041).
7. `AddLink`: the API checks the target is in the same project (the domain cannot); dependency cycles unchecked.
8. Activity: `data` is opaque text; no model/cost (request 2); `ActivityType.Assigned` has no producing event yet.
9. Not-found cases without a domain error (task, project, attachment, link target) use the shared 404 without a task-specific `code`.
10. `QueuedAgentRun` is a minimal local reference, marked `# SHARED-CANDIDATE`.

## Requests for changes outside owned files

1. Domain: add `TaskItem.Edit(title, description, now)` (validation as in `Create`, refuse in Done) so `UpdateTask` can patch `title` and `description`.
2. Domain: add model name and cost to the activity record (`ActivityEntry` / `TokenUsage`) if R12's "model and cost when known" must hold; today only input/output tokens exist.
3. Domain: add `TaskErrors.AttachmentNotFound` (and optionally `TaskNotFound`) so 404 responses can carry a stable `code`; an `AttachmentId` lookup is needed for download.
4. Lead: replace `QueuedAgentRun` with the agents module's `AgentRun` (or a shared `AgentRunRef` in `common.yaml`) at integration; reconcile the status enum.
5. Lead: wire the task path items into `openapi.yaml`, add a shared `PayloadTooLarge` (413) and `UnsupportedMediaType` (415) response to `common.yaml` if other modules need them, index ADRs 0038-0041 in `docs/adr/README.md`.
6. Infrastructure follow-up: expose the shadow `Version` property to the read model for the ETag; bind `Attachments:MaxSizeBytes` to configuration; define the cursor encoding for activity and comments (the repositories use skip/take).
7. Agents module (WS4): provide `GET /agent-runs/{runId}` as the target of the 202 `Location`, and the refinement round id used by `PromoteTask`.
