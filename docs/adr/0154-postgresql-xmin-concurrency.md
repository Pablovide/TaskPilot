# ADR 0154 - Optimistic concurrency on PostgreSQL's xmin

- Status: Accepted
- Date: 2026-12-13
- Amends: [0039](0039-optimistic-concurrency-etag-if-match.md), [0070](0070-atomic-optimistic-concurrency-port.md),
  [0103](0103-repository-link-rules-and-sync-state.md) (the version of `RepositoryLinks`)

## Context

The database moves from SQL Server to PostgreSQL, which has no `rowversion` type. Every aggregate root and `RepositoryLink` used a
shadow `byte[] Version` rowversion, read as a big-endian `long` for the `ETag` and the `version` field of the read models.

## Decision

- The shadow property `Version` is a `uint` concurrency token, generated on add and update. Npgsql maps that to the system column
  `xmin`, the id of the transaction that wrote the row version. The tables have no version column of their own.
- The port and the contract keep `long`. `EfUnitOfWork` and the read stores widen `uint` to `long`; saving narrows it with a checked
  cast. The callers compare `If-Match` with the loaded version first, so a value outside `uint` from a client is a 412, not an overflow.
- A lost race is still `UPDATE ... WHERE "Id" = @id AND xmin = @expected` matching no row. Under READ COMMITTED the second writer
  waits for the first to commit, checks the condition again on the new row and matches nothing.
- A unique violation is SQLSTATE 23505 and is still reported as `ConcurrencyErrors.PreconditionFailed`.
- A write to a child row does not change the `xmin` of its root. As before, every task command sets `UpdatedAt`, so the root is updated
  in the same save. A foreign key check locks the parent row but does not change its `xmin`.

## Options considered

- An explicit `integer` or `bigint` version column raised by the application or a trigger: rejected, one more column and rule per
  table for what the server already does.
- Widening the port to `uint`: rejected, it changes a Domain interface and its fakes without a gain.

## Consequences

- The version is opaque: compare it for equality only. It is not consecutive, and a later version can be a smaller number, because
  transaction ids wrap around after about four thousand million transactions.
- Two saves inside one explicit transaction give the same `xmin`. The application opens no explicit transactions; code that does
  must not expect the version to move between them.
- A dump and restore gives every row a new version. Clients holding an old `ETag` get 412 and reload.
