# ADR 0074 - Project access guard generalisation

- Status: Accepted
- Date: 2026-11-17
- Implements: [0033](0033-404-over-403-for-inaccessible-resources.md), [0053](0053-project-visibility-read-rule.md), [0070](0070-atomic-optimistic-concurrency-port.md)

## Context

Task 3.1 put the per-project check inside `TaskWriteGuard`, and the read stores filter lists with `ProjectVisibility.VisibleTo`.
Task 3.2 adds project, team and member operations that need the same rule.

## Decision

- `ProjectAccessGuard` (Domain.Impl, `TaskPilot.Domain.Projects.Access`) is the single per-resource check: `GetProjectAsync(projectId)`
  returns the project or `Projects.NotFound`; `GetTaskAsync(taskId)` returns the task with its project or `Tasks.NotFound`.
  Admin reaches every existing project; a member needs one of their teams granted (evaluated per request by `IProjectAccessService`, so a
  revoked grant or a removed member applies on the next call). Missing and inaccessible are the same answer (ADR 0033).
- `TaskWriteGuard` is built on it unchanged in behaviour (archived 409 and version 412 stay there; the archived rule is not an access rule).
- Lists cannot call a per-project guard: the read stores keep `ProjectVisibility.VisibleTo` (SQL). `ProjectAccessCoverage` records for
  every covered operation whether it is enforced by the guard or by the visibility filter, and a test pins the guard to the same truth
  table as `Project.HasAccess`, which `VisibleTo` mirrors (no database provider is available for a direct test; SQL Server tests are task 3.8).
- The module-dependency convention test exempts `TaskPilot.Domain.Projects.Access` as it does `Tasks.Commands`: the guard joins Projects,
  Identity and Tasks ports.

## Options considered

- Move the read stores to the guard: rejected, a list query would become N checks.
- Put the check in the repositories: rejected, repositories would need the caller.

## Consequences

New ProjectAccess services take `ProjectAccessGuard` and add their operationId to `ProjectAccessCoverage`. Known limitation: an assignee
who loses access keeps the assignment (U6).
