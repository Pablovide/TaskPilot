# ADR 0041 - Board as one unpaginated projection; attachment limits

- Status: Accepted
- Date: 2026-10-22

## Context

The board shows five fixed columns (D5) and must render in one call. Attachments are uploaded through the API (R13) and the domain takes the size limit as a parameter without a default.

## Decision

`GET /projects/{projectId}/board` returns the five columns, in board order, each with summary cards sorted by `position`; it is not paginated (R9). Cards omit description, links and history; `GetTask` returns the full task. Attachments use `multipart/form-data` with a 10 MiB limit declared in the contract (`x-max-size-bytes`), checked before buffering (413 `Tasks.AttachmentTooLarge`, although the domain classifies it as Validation) and passed to `TaskItem.AddAttachment` as `maxSizeBytes`. Download uses `Content-Disposition: attachment`. The storage key is never exposed.

## Options considered

- Paginate cards per column: rejected, R9 fixes an unpaginated board; revisit if a column grows past a few hundred cards.
- Domain-defined default limit: rejected, the domain deliberately has none (A-11.11).

## Consequences

Very large projects load many cards; an archive or Done-column cut-off is a follow-up. The limit must be bound to configuration in the implementation task.
