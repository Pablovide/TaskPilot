# ADR 0136 - Attachment removal and stored-file lifecycle

- Status: Accepted
- Date: 2026-12-07

## Context

Attachments could be added but not removed; the storage port deleted only to compensate a failed upload.

## Decision

- `TaskItem.RemoveAttachment(id, by, now)` returns the removed `Attachment` (so the caller knows the storage key) or
  `Tasks.AttachmentNotFound`, and raises `AttachmentRemoved` (activity type 19, `{attachmentId, fileName}`).
- Any user with access to the project may remove any attachment: the same trust level as uploading, no uploader-only rule.
  Allowed in every status, Done included, and while blocked.
- `DELETE /tasks/{taskId}/attachments/{attachmentId}`: 204, `If-Match` required (ADR 0039), 409 on an archived project.
- The stored file is deleted only after the commit succeeded. A failed delete is logged and does not change the answer; an
  idempotent cleanup at Api start removes files without a row, skipping files younger than 10 minutes (an upload writes the file
  before its row). For that, `IAttachmentStorage.ListKeysAsync` returns each key with its write time.

## Options considered

- Delete the file before the commit: rejected, a failed commit would leave a row without content.
- Soft delete: rejected, not requested; the activity entry keeps the record.

## Consequences

No schema change for removal itself. An orphan file can exist until the next Api start.
