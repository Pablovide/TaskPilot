# WS2 report - Teams and projects (task 3.2)

Branch: `Pablovide/feat-users-rbac-ws2` (from the integrated `feat/users-rbac` @ d218840). Not pushed.

## Summary

The 13 team and project operations are implemented end to end (ListTeams, CreateTeam, GetTeam, AddTeamMember, RemoveTeamMember, CreateProject,
GetProject, ArchiveProject, UnarchiveProject, ListProjectAccess, GrantProjectAccess, RevokeProjectAccess, ListProjectMembers). Every ProjectAccess
operation goes through `ProjectAccessGuard` and is in `ProjectAccessCoverage`; the parity test is green with GetProject, ListProjectAccess and
ListProjectMembers moved from pending to covered. `501` is gone from the 13 operations; `ProjectRepositoryController` is untouched.

## Files

- Domain.Contracts: `Identity/Teams/Queries/{ITeamReadStore,TeamReadModel,TeamMemberReadModel}`, `Projects/Queries/{IProjectReadStore (extended),ProjectAccessReadModel,ProjectMemberReadModel,ProjectMemberPage}`, `Projects/ProjectErrors.cs` (+`CursorInvalid`).
- Domain.Impl: `Identity/Teams/{TeamCommands,TeamQueries}`, `Projects/Commands/ProjectCommands`, `Projects/Queries/ProjectDetailQueries`, `Projects/Access/ProjectAccessCoverage` (3 ids), `DomainServiceCollectionExtensions` (4 registration lines).
- Infrastructure.Impl: `Queries/ProjectReadStore` (shared projection, Get, ListAccess, ListMembers, TeamExists), `Queries/TeamReadStore`, `QueriesServiceCollectionExtensions` (1 line).
- Api: `Controllers/Projects/{Projects,ProjectAccess,ProjectMembers,Teams,TeamMembers}Controller`, `Contracts/Projects/{ProjectMappings,ProjectErrorFields}`.
- Tests: `Domain.Tests/Identity/Teams/{Commands,Queries}/**`, `Domain.Tests/Projects/{Commands,Queries}/**`, `Api.Tests/Http/TeamsAndProjectsMappingTests`; edited `Api.Tests/Auth/AuthorizationParityTests` (pending list) and `Domain.Tests/Projects/Access/ProjectAccessCoverageTests` (expected list).
- Docs: ADR 0076, `docs/domain/rule-coverage.md` (I-17, I-18, I-19).

## Decisions implemented

U1, U2, U3 (visibility: teams admin-all/member-own; members via granted teams, deduplicated, active flagged, admins only through a granted team), U6, U7, U8, B3, B4, B5, B9, B12.

## Tests added

Domain.Tests 1092 -> 1170 (+78 across TeamCommandsTests, TeamQueriesTests, ProjectCommandsTests, ProjectDetailQueriesTests, theory cases included). Api.Tests 101 -> 129 (+28 mapping/status/field cases). Every service method has success plus every error branch (404 missing and inaccessible, 409, 400, archived, member-not-admin, save race).

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (src) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1170 passed, Api.Tests 129 passed |
| web `npm run lint` / `typecheck` / `build` | NOT RUN: no `web/` change and no `node_modules` in this worktree; nothing to affect |
| Playwright e2e, redocly lint | NOT RUN: need the compose stack (forbidden by brief); contract unchanged |
| SQL translation of the new EF queries (`ProjectReadStore.GetAsync/ListMembersAsync`, `TeamReadStore`) | NOT RUN: no DB provider in unit tests (task 3.8); they reuse the patterns of `ListForUserAsync` and `ProjectVisibility` (strongly typed id comparisons). First runtime check is WS4 `api-admin.spec.ts` |

## DECISION items

- D1: failed save (concurrent writer, or unique-index race on team name/project key) -> `Concurrency.Conflict` 409 with `DiscardChanges`; teams/projects have no ETag, so 412 would be wrong. Rejected: letting `PreconditionFailed` (412) through.
- D2: Archive/Unarchive enforce Administrator in `ProjectCommands` (`Projects.NotAdmin` 403) besides the AdminOnly attribute, because the domain methods take no role. Rejected: trusting the attribute only.
- D3: grant target existence is `IProjectReadStore.TeamExistsAsync`, not `ITeamRepository`, because `DependencyConventionTests` forbids Projects services depending on Identity ports. Rejected: a third exempt namespace.
- D4: new `Projects.CursorInvalid` (400, `errors.cursor`) for ListProjectMembers instead of reusing `Tasks.CursorInvalid`; own `ProjectMemberPage` instead of Tasks' `ReadPage`.
- D5: AddTeamMember checks team (404 `Common.NotFound`) then user (404 `Identity.UserNotFound`) before the domain call, so an empty user id is a 404, never the domain's ArgumentException.
- D6: Location headers: `/projects/{id}`, `/teams/{id}`, `/projects/{id}/access/{teamId}`, `/teams/{id}/members/{userId}` (the DELETE routes of the same resources).
- D7: GetProject on an archived project works for anyone with access; Grant/Revoke on archived projects stay allowed (existing domain decision).
- D8: `ProjectErrorFields` is public (Api.Tests cannot see internals; no InternalsVisibleTo exists).
- D9: ListProjectAccess ordered by grant date then team id; ListProjectMembers by display name then id (contract).
- D10: the 3.1 test `ProjectAccessCoverageTests` (WS0) had a hard-coded list of 13; I extended it by the 3 ids (the brief allows the list edit).

## Requests for changes outside owned files

- Lead: conventions error table row for `Projects.CursorInvalid` (400, `errors.cursor`, ListProjectMembers); no contract change needed.
- Lead: `docs/adr/README.md` row for ADR 0076; `docs/api/coverage.md` implementation status (13 more operations implemented by WS2).
- Lead: when merging, `AddDomain` and `QueriesServiceCollectionExtensions` each have WS2 lines (trivial merge with WS1).
