# ADR 0142 - Attachment file deleted after commit, orphan cleanup on start; Move refused while an agent run is active

- Status: Accepted
- Date: 2026-12-07

## Context

Removing attachment metadata and moving a task while an agent run is active need ordering guarantees shared by API and domain services.

## Decision

- Attachment removal requires project access and If-Match, checks the expected version before the archived-project rule, removes the attachment row in the aggregate, and commits before attempting stored-file deletion.
- A failed post-commit file deletion is logged at Warning as `AttachmentFileDeleteFailed` with task and attachment identifiers only. The API still returns 204. Startup cleanup deletes keys older than ten minutes only when no attachment row refers to that exact key; each run is idempotent and failures do not prevent startup.
- Human status-changing moves check for any queued or running agent run after access, If-Match and request validation and before domain transition. A same-column position update is permitted while a run is active.

## Options considered

- Delete the stored file before saving metadata: rejected because a failed commit would leave a live row without content.
- Refuse every position update during an agent run: rejected because reordering does not change task status or affect the run.
- Delete recent files with no row: rejected because upload writes bytes before committing metadata.

## Consequences

A file deletion failure can leave an orphan until a later API startup. Status changes cannot race an active agent run through the human Move endpoint.
