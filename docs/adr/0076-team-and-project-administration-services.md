# ADR 0076 - Team and project administration services

- Status: Accepted
- Date: 2026-11-17
- Implements: [0031](0031-problem-details-and-error-code-mapping.md), [0033](0033-404-over-403-for-inaccessible-resources.md), [0074](0074-project-access-guard-generalisation.md)

## Context

Task 3.2 turns 13 team and project operations from 501 stubs into real ones. The domain already has `Team`, `Project`, access grants and
errors; what is missing is the application layer and the read side.

## Decision

- Services in Domain.Impl: `TeamCommands`, `TeamQueries`, `ProjectCommands`, `ProjectDetailQueries` (`ProjectQueries` keeps ListProjects).
  `now` is a parameter (B12). Every operation on an existing project loads it through `ProjectAccessGuard`.
- Read stores: `ITeamReadStore` (new) and a wider `IProjectReadStore` (get, grants, members, team-exists). GetProject and ListProjects share
  one projection so their derived fields never drift. Team visibility (admin all, member own teams) lives in the store beside
  `ProjectVisibility`.
- Writes use `IOptimisticUnitOfWork.SaveCheckedAsync`. Teams and projects declare no ETag (ADR 0039), so any failed save (concurrent writer, or
  a unique-index race on team name or project key) answers `Concurrency.Conflict` 409 and the tracked state is discarded.
- Archive/Unarchive take no role in the domain; the application refuses a non-administrator with `Projects.NotAdmin` as defence in depth
  behind the `AdminOnly` policy. Grant/Revoke use the role check the domain already has.
- Grant target existence is asked through `IProjectReadStore.TeamExistsAsync`, so the Projects services do not take Identity ports (module
  dependency convention) and no new convention exemption is needed.
- ListProjectMembers uses an opaque offset cursor like the task lists, with a new `Projects.CursorInvalid` (400, `errors.cursor`).

## Consequences

- An assignee who loses access through a revoked grant or a removed member keeps the assignment (U6, listed in `rule-coverage.md`).
- Two administrators racing on the same name or key get one 409 instead of a 500.
- `Projects.CursorInvalid` needs a row in the conventions error table (requested from the lead).
