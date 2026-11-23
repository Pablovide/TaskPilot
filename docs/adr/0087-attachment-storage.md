# ADR 0087 - Attachment storage: port, local file adapter, volume

- Status: Accepted
- Date: 2026-11-23
- Implements: A5, C3, C11, C12 of task 3.4 (`docs/orchestration/attachments-activity/contract.md`)
- Relates to: [0039](0039-optimistic-concurrency-etag-if-match.md) (upload is append-only), [0066](0066-contracts-and-impl-project-split.md)

## Context

R13 wants file attachments on tasks. The `Attachments` table keeps the metadata and a `StorageKey`; the bytes must live outside SQL.
The Docker stack runs the API as a non-root user, and the files must survive container re-creation.

## Decision

- **Port.** `IAttachmentStorage` in Domain.Contracts (`TaskPilot.Domain.Common.Storage`): `SaveAsync(projectId, taskId, attachmentId,
  stream, maxBytes)` returns `StoredAttachment(StorageKey, BytesWritten)`; `OpenReadAsync(key)` returns a read stream or `null` when
  nothing is stored; `DeleteAsync(key)` is for compensation only and is idempotent. There is no attachment deletion or replacement in
  this task.
- **Key.** `{projectId}/{taskId}/{attachmentId}`, three lowercase "D" Guids joined by `/`, built by `AttachmentStorageKey.Create` only
  from the three ids. The service generates `AttachmentId.New()` BEFORE storing and passes the same id to `TaskItem.AddAttachment`, so
  the key exists before the row (C3). The original file name is metadata and never part of the key or the path.
- **Local file adapter.** `LocalFileAttachmentStorage` (Infrastructure.Impl, singleton) writes under `Attachments:RootPath`.
  Every operation validates the key against the exact pattern (anything else, including `..`, rooted paths, backslashes, extra or
  empty segments, uppercase or braces, is an `ArgumentException`) and then checks that the resolved full path is inside the root.
  A write goes to a temp file in the same directory (`.<guid>.tmp`, never a valid key) and is moved into place, so no half-written file
  ever sits under a final key; a failed or oversized write deletes its temp file. Reads open a read-only sequential stream; no
  buffering of the whole file.
- **Size cap, streaming.** `SaveAsync` counts bytes while copying and throws `AttachmentSizeLimitExceededException` as soon as the
  count passes `maxBytes` (the temp file is deleted). The upload action maps it, the domain's `Tasks.AttachmentTooLarge` and the
  Kestrel/multipart limits to the same 413 problem (C11). Rejected: a typed failure return (the cap is hit mid-request and the
  caller must abort anyway). The default limit `Attachments:MaxSizeBytes` is 10485760 (10 MiB); the API reads the same options.
- **Compensation.** Upload order: stream to storage, then `AddAttachment`, then save. If the domain refuses or the save fails, the
  service calls `DeleteAsync` and returns the error. A crash between the two steps can leave an orphan file under a key no row points
  to; it is never served and is acceptable for the MVP (a sweep is not built).
- **Configuration and volume.** Options `AttachmentOptions` (`Attachments:RootPath`, `Attachments:MaxSizeBytes`). In containers
  compose sets `Attachments__RootPath=/var/lib/taskpilot/attachments` on a named volume `attachments` mounted in the `api` service
  only (the worker never touches files). The Dockerfile creates that directory and gives it to `$APP_UID` before `USER`, because a
  named volume copies the image directory's ownership on first mount. When `RootPath` is not set (Development, tests) the adapter uses
  `<temp>/taskpilot-attachments`. `docs/dev/running-locally.md` says how to wipe the files.
- **Always a download.** The API never serves an attachment inline: `Content-Disposition: attachment`, `X-Content-Type-Options:
  nosniff`, the stored content type. Because of that there is **no content-type allow-list** (an HTML or SVG upload cannot run in the
  app's origin). Range requests are not supported.

## Consequences

- Backups must include the `attachments` volume together with the database; a restored database without the volume answers 404
  `Tasks.AttachmentContentMissing` for the files it lost.
- A different store (object storage) means a new adapter behind the same port; keys stay opaque to everything above it.
- A file system volume is single-node: running two API replicas needs shared storage or a new adapter.
