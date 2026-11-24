# ADR 0093 - Attachments, links and activity E2E strategy

- Status: Accepted
- Date: 2026-11-23
- Implements: A10 of task 3.4 (`docs/orchestration/attachments-activity/contract.md`)
- Relates to: [0079](0079-e2e-login-fixture-and-login-rate-limit-setting.md) (shared logins), [0085](0085-board-e2e-strategy.md) (data isolation, sessions), [0088](0088-activity-data-schema-v1.md) (what `data` holds), [0090](0090-attachment-upload-and-download.md), [0091](0091-task-links.md), [0092](0092-web-attachments-links-timeline.md)

## Context

Task 3.4 adds multipart uploads up to a hard size limit, downloads with security headers, directional links between tasks and a real
timeline written by in-process handlers. The unit tests of the backend call actions directly (no model binding, no Kestrel limits, no
proxy) and the repository has no SQL integration tests until 3.8, so the E2E suite is the only place where binding, limits, the Next
proxy, the read queries and the handler writes are exercised together. A first live probe already found bugs of exactly that kind.

## Decision

- **Files are generated buffers, never fixtures on disk.** `makeBuffer(size, seed)` fills a `Buffer` with a repeating, non-constant byte
  pattern, so a truncated, shifted or re-encoded download is detected by `Buffer.compare`, and no binary file is committed. Uploads go
  through Playwright's `multipart` option (API specs) or `setInputFiles({ name, mimeType, buffer })` (UI specs).
- **Size edges are exact.** The API spec uploads exactly 10 MiB (expects 201 and the same `sizeBytes`), then 10 MiB + 1 byte (expects 413
  `Tasks.AttachmentTooLarge` and no stored row), both through the Next proxy, because the proxy's own body limit
  (`proxyClientMaxBodySize`) is part of the behaviour under test (C16). Empty file and missing `file` part are 400. The UI spec checks the
  client-side refusal text and asserts that no `POST .../attachments` was sent.
- **Downloads are asserted at two levels.** The API spec compares bytes and every header (`Content-Disposition` starting with `attachment;`
  and carrying `filename*=UTF-8''` with the percent-encoded non-ASCII name, an ASCII-only fallback `filename`, `nosniff`, `Content-Length`,
  the stored content type). The UI spec uses `page.waitForEvent("download")`, `suggestedFilename()` and the downloaded file's bytes: the
  download goes through fetch-as-blob and an object URL (A7), so only a real download event proves the bearer token and the file name work.
- **Activity order is asserted from the API, not the screen.** One test walks a task through every write of 3.1 and 3.4 in a fixed order,
  reads `ListTaskActivity` (newest first), reverses it and compares the type list to the expected oldest-first list; the `data` of each
  entry is compared as parsed JSON with exact objects (`v`, ids, names, keys). Times are asserted non-increasing; the tie-break by id
  is not asserted because entries of different requests never share a timestamp. A reorder inside a column asserts that nothing was
  written (A3). The UI spec asserts the visible order of the three lines of a link round trip (removed, linked, created).
- **Sensitive content is proven absent with distinctive strings.** The description, the new title, the block reason, the comment body and
  the edited body each carry a unique token (`COMMENT-<suffix>-lemur`); the whole concatenated `data` of the task must contain none of them.
- **Data isolation and sessions follow ADR 0085.** A throwaway project (and a second one, as the "other project" for link targets) per spec
  file, ada and grace as members, the outsider with no access, unique titles, archive in `afterAll`. Archived-project cases archive and
  unarchive the throwaway project through the admin API inside a `try/finally`, so the state is restored even when an assertion fails.
- **Product bugs are `test.fixme`, not workarounds.** A test that exposes a product defect stays in the suite as `test.fixme` with the reason
  and a finding in the workstream report; the E2E never changes product code and never weakens an assertion to pass.
- **Screenshots** (1440x900, `docs/orchestration/attachments-activity/screens/`) are taken after the page reached its final state
  (an expected element is visible), on data created by the test with fixed titles, no sleeps. A full run rewrites earlier tasks' PNGs; they
  are restored with `git restore` before committing (as in 3.2 and 3.3).

## Consequences

- The suite catches what unit tests cannot (multipart binding, request limits, proxy limits, EF queries, handler writes). It needs the
  full stack and takes a few extra seconds per 10 MiB upload (two of them per run).
- Rejected: a binary fixture folder (repository noise, hides truncation bugs behind constant content); asserting the order only in the UI
  (a UI bug and an API bug would cancel out); a Range or resume test (Range is not supported, DECISION of 3.4).
