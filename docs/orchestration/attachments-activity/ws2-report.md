# WS2 report - Attachments and links backend (task 3.4)

Branch: `Pablovide/feat-attachments-activity-ws2`. Last commit: the one that adds this report (`git log -1`).

## Summary

The five stub operations answer for real: `UploadAttachment` (streamed multipart, config-bound limits, compensation), `ListAttachments`,
`DownloadAttachment` (attachment-only, nosniff, safe header), `AddLink` and `RemoveLink`. The additive read fields are in: `links` with
target key/title/status, `linkedFrom`, card `linkCount` and `blockedByOpen` (one grouped query per board). ADRs 0090 and 0091 are written
(both used). Runtime OpenAPI (fetched from a started Api) shows exactly the contract's statuses for the five operations and a required
multipart body with a binary `file` part. Authorization parity is green with the five removed from the pending list.

## Files

- Domain.Impl `Tasks/Commands/`: `AttachmentCommands`, `AttachmentDownload`, `AttachmentFileName`, `AttachmentLimits`, `LinkCommands`,
  `AddLinkInput`, `RemoveLinkInput`; `Projects/Access/ProjectAccessCoverage.cs`; `DomainServiceCollectionExtensions.cs` (two registrations).
- Domain.Contracts `Tasks/Queries/`: new `AttachmentReadModel`, `IncomingTaskLinkReadModel`; changed `TaskLinkReadModel`, `TaskDetailReadModel`
  (`LinkedFrom`, trailing default), `TaskCardReadModel` (`LinkCount`, `BlockedByOpen`, trailing defaults), `ITaskReadStore` (two default members).
- Infrastructure.Impl `Queries/TaskReadStore.cs`, `BoardReadStore.cs`.
- Api: `AttachmentsController`, `LinksController`; `Contracts/Tasks/*` (DTOs, mappings, `IncomingTaskLinkDto`); `Http/ContentDispositionHeader`,
  `UploadSizeLimitAttribute`, `MultipartFileBodyAttribute`, `ResultExtensions` (413 only); `Program.cs` (limits registration, multipart OpenAPI transformer).
- Tests: Domain.Tests `AttachmentCommandsTests`, `AttachmentFileNameTests`, `LinkCommandsTests`, `Fakes/FakeAttachmentStorage`, `Fakes/RollbackUnitOfWork`;
  Api.Tests `Http/AttachmentsHttpTests`, `Http/UploadHarness`; edited `AuthorizationParityTests` (pending list) and
  `Domain.Tests/Projects/Access/ProjectAccessCoverageTests` (expected operation set, outside the owned list: it pins the coverage set, see below).
- Docs: ADRs 0090, 0091, this report.

## Decisions implemented

A5 (upload, list, download, errors, compensation), A6 (links, same project, linkedFrom, card counts, Done allowed), A9 (runtime status sets,
no 501), A10 (service and Api tests), C3 (id first), C7 (one `LinkTargetInvalid` body), C9, C10, C11 (limits), C12 (options, sanitiser).

## Runtime status codes (for the lead's parity check)

| Operation | Statuses |
|---|---|
| UploadAttachment | 201, 400 (`Tasks.AttachmentInvalid`, `Validation.Failed`), 401, 404, 409 (`Projects.Archived`, `Concurrency.Conflict`), 413 (`Tasks.AttachmentTooLarge`), 429 |
| ListAttachments | 200, 401, 404, 429 |
| DownloadAttachment | 200, 401, 404 (`Tasks.NotFound`, `Tasks.AttachmentNotFound`, `Tasks.AttachmentContentMissing`), 429 |
| AddLink | 201, 400 (`Tasks.SelfLink`, `Tasks.LinkTargetInvalid`, `Validation.Failed`), 401, 404, 409 (`Tasks.DuplicateLink`, `Projects.Archived`), 429 |
| RemoveLink | 204, 401, 404 (`Tasks.NotFound`, `Tasks.LinkNotFound`), 412, 428, 429 |

Declared by `ProducesResponseType` (verified from `/openapi/v1.json` of a started Api): identical sets; 429 comes from the global limiter as before.

## Tests added

- Domain: upload key format, 404/409 before storage, bad name, declared length, stream over limit (no file, no row), exactly the limit, empty file
  (compensated), retry re-using the stored file, three lost races (deleted), save exception (deleted and rethrown), list oldest first and hidden 404,
  download (bytes, not found, content missing, inaccessible, archived); 30+ sanitiser cases; links: key/title/status, default type, no status change,
  other project, missing = invisible = foreign (same error), self, duplicate, archived, retry from a fresh load, remove twice (404), stale version (412), 404.
- Api: multipart binding (valid, missing part, no filename, empty, wrong content type, truncated), every 413 path (over limit, chunked, Kestrel
  exception, declared length via the filter, domain error mapping), download headers (attachment, nosniff, length, no Range), 404 codes, header
  encoding (`résumé 2026.pdf`, quotes, CR/LF, `;`, `%`, `../../etc/passwd`, CJK, blank).

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1323 passed, Api.Tests 222 passed, 0 failed |
| `git grep NotImplementedYet src/TaskPilot.Api/Controllers/Tasks` | none of the five (stubs of 3.5-3.7 modules are elsewhere) |
| Runtime `/openapi/v1.json` of a started Api (dummy connection string, no DB use) | statuses as above; UploadAttachment has a required `multipart/form-data` body with a binary `file` |
| Web (`npm run lint/typecheck/build`), Playwright | NOT RUN: no web file touched; needs the full stack, lead runs it |
| Real HTTP end to end (Kestrel limits, SQL read stores `TaskReadStore`/`BoardReadStore`, ListTaskActivity ordering) | NOT RUN: needs SQL Server; no integration tests until 3.8. The EF queries were compiled but not executed |

## DECISION items

- D1 `MultipartReader` instead of `IFormFile` (streaming, guard before the first byte, one catch for every oversize path); rejected `IFormFile`.
- D2 `[UploadSizeLimit]` resource filter instead of a literal `[RequestSizeLimit(...)]`: same effect (Kestrel feature + early refusal of a declared length) with the limit read from `AttachmentLimits`, the single source registered from `Attachments:MaxSizeBytes`; rejected a second literal.
- D3 The reader's per-part body limit is off: it trips on a whole buffer read before the byte-exact storage cap, so `InvalidDataException` is always a malformed body (400), never a size breach. A truncated body (`IOException` "Unexpected end of Stream") is also 400.
- D4 Domain.Impl has no logging package: the Warning for `AttachmentContentMissing` is logged in the controller. Rejected: adding a package.
- D5 The download goes through the guard (`Access.GetTaskAsync`), coverage `Guard`; `ListAttachments` is `VisibilityFilter`. Reads stay open on archived projects.
- D6 Append-only retry re-uses the file already stored (stream is single-use), same id and key; every final failure deletes it; a failing delete is swallowed (orphan unreachable).
- D7 Content type kept only if `type/subtype`, no control characters, at most 255; else `application/octet-stream`.
- D8 `ITaskReadStore` gets two default interface members (`ListAttachmentsAsync`, `GetAttachmentAsync`) so the three existing test doubles compile untouched; the real store overrides them. Rejected: a new port (needs a lead-only registration) or editing the doubles.
- D9 `Content-Disposition` is built by `ContentDispositionHeader` (not `ContentDispositionHeaderValue`, whose `FileNameStar` setter would re-encode an encoded value); both `filename` and `filename*` always present.
- D10 `AttachmentDto` gains `uploaderDisplayName` (the brief asks for the uploader name; see requests).
- D11 Link target check is "missing or other project" (same project already implies visible after the guard); no extra access call.
- D12 `AddLink` with an undefined `linkType` number is a 400 `Validation.Failed` (`errors.linkType`) rather than letting the domain throw.
- D13 Location of `AddLink` is `/api/v1/tasks/{taskId}/links/{linkId}`, of `UploadAttachment` the download URL.
- D14 `ListTaskActivity` ordering (newest first, id descending) is already implemented in `TaskReadStore`; no SQL-free test is possible (no EF provider in the tests), so none was added.
- D15 `ProjectAccessCoverageTests` (Domain.Tests, not in the owned list) was updated: it pins the exact set of covered operations and would fail for any implementation of the five.

## Requests for changes outside owned files

- `docs/api/modules/tasks.yaml`, schema `Attachment`: add the property (additive, optional on the wire is fine; the runtime always sends it) and keep `additionalProperties: false` consistent:
  ```yaml
  uploaderDisplayName:
    type: string
    description: Display name of the user who uploaded the file ("Unknown user" when the user no longer exists).
  ```
  and add `uploaderDisplayName` to `required`, plus `uploaderDisplayName: Ada Lovelace` in the `Attachment` and `AttachmentList` examples. WS3 can show the uploader without a second request.
- Lead: `docs/api/coverage.md` implementation status (five operations) and the `Domain changes requested` prune; `docs/adr/README.md` rows for 0090 and 0091.
- Lead: confirm the Next proxy passes a 10 MiB multipart body and the 413 unchanged (C16); not verifiable here.
