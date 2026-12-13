# ADR 0070 - Atomic optimistic concurrency port

- Status: Accepted
- Date: 2026-11-16
- Implements: [0039](0039-optimistic-concurrency-etag-if-match.md)

## Context

ADR 0039 requires `If-Match` on task writes, but comparing the header with a freshly read version and then saving is a race: another writer can commit between the two steps. The check must be part of the UPDATE. EF Core already uses the shadow `Version` rowversion as a concurrency token, but nothing let the service hand the expected version to persistence, and `DbUpdateConcurrencyException` was untranslated (the domain had no error for it).

## Decision

- `IOptimisticUnitOfWork : IUnitOfWork` (Domain.Contracts). `GetLoadedVersion(aggregate)` reads the version a tracked aggregate was loaded with; `SaveChangesAsync(aggregate, expectedVersion)` sets the expected version as the ORIGINAL value of the `Version` token (big-endian `long`, as `TaskReadStore` reads it) so the UPDATE only matches an unchanged row; `SaveCheckedAsync()` checks every tracked aggregate against its loaded version (append-only operations, and the `Project` row bumped by CreateTask); `DiscardChanges()` clears the tracker between retries. `IUnitOfWork.SaveChangesAsync` is unchanged for the seeder and auth.
- No EF type crosses the port: `DbUpdateConcurrencyException` becomes `Result.Failure(ConcurrencyErrors.PreconditionFailed)`. `ConcurrencyErrors` has `PreconditionRequired` (428), `PreconditionFailed` (412) and `Conflict` (409), with new `ErrorType.PreconditionRequired` / `PreconditionFailed` so the Api maps by kind.
- `TaskWriteGuard` (Domain.Impl, `Tasks/Commands`) is the single entry of every task write, in this order: load (404 `Tasks.NotFound`), project access (404, never 403), archived project (409 `Projects.Archived`), expected version versus loaded version (412 before any domain rule, so a stale client reloads instead of getting a misleading 409). It also saves with the right version and runs append-only commands (CreateTask, AddComment) up to 3 attempts, discarding state between attempts, then answering 409 `Concurrency.Conflict`. Task 3.2 extends it with roles in this one place.
- `If-Match` is exactly one strong tag `"<long>"`; weak tags, lists, `*` and non-numbers are 400 `Validation.Failed` (`errors["If-Match"]`), a missing header is 428. `*` is rejected because it would turn the write into last-writer-wins.
- The convention test that forbids a module from depending on another one exempts the `TaskPilot.Domain.Tasks.Commands` namespace: the task command services orchestrate Tasks, Projects and Identity ports in one use case. Model and ports in Domain.Contracts stay checked.

## Options considered

- Compare then save: rejected, not atomic.
- An `expectedVersion` argument on `ITaskItemRepository.UpdateAsync`: rejected, the repository does not own the save and the Project row would stay unchecked.
- Throw a domain exception: rejected, the Result pattern (ADR 0005) is how failures travel.
- A migration for an explicit version column: rejected, the `Version` rowversion already exists.

## Consequences

Every task command sets `UpdatedAt` (they do), so the root is always Modified and the conditional UPDATE is issued; a command that changed only child rows would skip the check. Integration tests against SQL Server (task 3.8) must prove the race; unit tests use a fake port that models the check.

## Amendment (2026-12-13, PostgreSQL)

The token is PostgreSQL's `xmin`, a `uint` ([ADR 0154](0154-postgresql-xmin-concurrency.md)), where this text says `rowversion` and
big-endian `long`. The port keeps `long`: the adapter widens on read and narrows with a checked cast on save. The rule that every task
command sets `UpdatedAt` still holds, because a write to a child row does not change the `xmin` of its root. The race is proved against
a server by `PostgresPersistenceTests` (opt-in, `TASKPILOT_PG_TEST`).
