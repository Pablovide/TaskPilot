# ADR 0090 - Attachment upload and download over HTTP

- Status: Accepted
- Date: 2026-11-23
- Implements: A5, C3, C11, C12 of task 3.4 (`docs/orchestration/attachments-activity/contract.md`)
- Relates to: [0039](0039-optimistic-concurrency-etag-if-match.md) (upload is append-only), [0087](0087-attachment-storage.md) (port and adapter),
  [0033](0033-404-over-403-for-inaccessible-resources.md)

## Context

`UploadAttachment`, `ListAttachments` and `DownloadAttachment` were 501 stubs. ADR 0087 gave the storage port; this one records how the
HTTP surface and the service use it: where the limits bite, how a failed upload is compensated, and how a download stays harmless.

## Decision

- **Limits before buffering.** One value, `Attachments:MaxSizeBytes` (10 MiB), is registered once as `AttachmentLimits` (Program.cs) and
  read by everything else. The upload action carries `[UploadSizeLimit]`, the configuration-bound twin of `[RequestSizeLimit(10 MiB +
  64 KiB)]` (an attribute argument cannot read configuration): it sets Kestrel's `MaxRequestBodySize` and refuses a declared
  `Content-Length` above the limit with 413 before any byte is read. A chunked or lying body fails mid-read with Kestrel's
  `BadHttpRequestException` 413; a part crossing the cap trips `AttachmentSizeLimitExceededException` in the storage adapter; the domain
  re-checks `sizeBytes <= maxSizeBytes`. All four answer the same 413 problem `Tasks.AttachmentTooLarge` (the Api maps that code to 413
  in `ResultExtensions`; the domain keeps it a Validation error).
- **Streaming, `MultipartReader` instead of `IFormFile`.** `IFormFile` binds before the action: the body would be read and spooled to a
  temp file before the project guard runs, and an oversize body would surface as a model-state error. The action reads the multipart
  sections itself and hands the `file` part's stream straight to the service, so the guard runs before the first byte of the file is
  consumed and nothing is buffered whole in memory. The reader's own per-part limit is off (it trips on a full buffer read, before the
  byte-exact storage cap); `InvalidDataException` and a truncated body are therefore malformed requests (400 `Tasks.AttachmentInvalid`),
  never size breaches. The runtime OpenAPI document still shows a required multipart body with a binary `file` part, through
  `[MultipartFileBody]` and one operation transformer in Program.cs.
- **Service order.** Guard load first (404 inaccessible, 409 archived), then name and declared-length checks, then `SaveAsync` under a
  fresh `AttachmentId`, then `TaskItem.AddAttachment`, then the guarded save (append-only, `RunAppendOnlyAsync`). A version race is
  retried from a fresh load; the stream cannot be read twice, so the retry re-uses the file already stored under the same id and key.
- **Compensation.** Any final failure (domain refusal, three lost races, any exception) deletes the stored file; an exception is
  rethrown after the delete. A failing delete is swallowed so it cannot replace the real answer: the orphan is unreachable (no row,
  unique key). Known limit, as in 0087: a crash between store and save leaves an orphan.
- **File name and type.** The name is sanitised for display (directory parts of both slash kinds, control characters, trim, 255
  with the extension kept, nothing usable = 400); it is never part of the key. The part's content type is kept if it looks like
  `type/subtype` (no control characters, 255 at most), else `application/octet-stream`. No content-type allow-list: safety comes from the
  download rules below.
- **Download.** Through the project guard (it already loads the aggregate that holds the storage key, which no read model exposes);
  reads stay open on archived projects. Response: `Content-Disposition: attachment; filename="<ASCII fallback>"; filename*=UTF-8''<percent
  encoded>` built by `ContentDispositionHeader` (the fallback keeps only printable ASCII without quote, backslash, semicolon or percent;
  the extended value only attr-chars and `%XX`, so CR/LF, quotes and `;` cannot break the header), the stored `Content-Type` (octet-stream
  when it does not parse), `X-Content-Type-Options: nosniff`, `Content-Length`. Never inline.
- **No Range.** `FileStreamResult` without range processing, no `Accept-Ranges`: attachments are at most 10 MiB, and range support
  would add partial-content cases for no user need.
- **Missing file.** A row whose file is gone, or whose key cannot be opened, is 404 `Tasks.AttachmentContentMissing`; the controller
  logs a Warning (the Domain assemblies have no logging dependency). An attachment id not on the task is 404 `Tasks.AttachmentNotFound`.
- **List.** Oldest first (then id), with the uploader's display name, filtered by `ProjectVisibility` in SQL (404 when the task is not
  visible). `ListAttachments` is `VisibilityFilter` in `ProjectAccessCoverage`; upload, download, AddLink and RemoveLink are `Guard`.

## Consequences

- An oversize upload is refused cheaply when the length is declared and byte-exactly otherwise; no path buffers the file in memory.
- A download of attacker-chosen content cannot execute in the app's origin (attachment + nosniff).
- The retry reusing the stored file means an upload that keeps losing the race ends as 409 `Concurrency.Conflict` after deleting the file.
- Rejected: `IFormFile`; a literal `[RequestSizeLimit]` (second source of the limit); an allow-list of types; Range support; failing the
  request when the compensating delete fails.
