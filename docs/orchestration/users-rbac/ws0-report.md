# WS0 report - Foundation (task 3.2)

Branch: `Pablovide/feat-users-rbac-ws0` (from main @ 0698fb9). Not pushed.

## Summary

Project access guard in Domain.Impl with `TaskWriteGuard` rebuilt on it; U4 revocation in `User.ChangeRole` / `ChangePassword`; shared B3
errors; `[Authorize(Policy = AdminOnly)]` on all 17 Administrator actions; authorization parity test (64/64); ADRs 0072-0074; auth.md and
rule-coverage updated. No contract change, so the YAML bundle, JSON fixture and redocly were not touched (fixture was already correct).

## Files

- `src/TaskPilot.Domain.Impl/Projects/Access/`: `ProjectAccessGuard.cs`, `AccessibleTask.cs`, `ProjectAccessCoverage.cs`, `AccessEnforcement.cs`
- `src/TaskPilot.Domain.Impl/Tasks/Commands/TaskWriteGuard.cs`, `TaskCommands.cs` (create path), `DomainServiceCollectionExtensions.cs`
- `src/TaskPilot.Domain.Contracts/Identity/Users/User.cs`, `IdentityErrors.cs`, `Auth/AuthErrors.cs`
- `src/TaskPilot.Api/Controllers/**` (attributes and usings only: Admin/Users, Admin/AiProvider, Projects/Projects, ProjectAccess, Teams, TeamMembers)
- Tests: `Domain.Tests/Identity/Users/{UserSessionRevocationTests,RefreshAfterSessionChangeTests}`, `Identity/SharedIdentityErrorsTests`,
  `Projects/Access/{ProjectAccessGuardTests,ProjectAccessCoverageTests}`, `Api.Tests/Auth/{AuthorizationParityTests,ProjectAccessTruthTableTests,ProblemAuthorizationResultHandlerTests}`;
  edited `UserLifecycleTests`, `TaskWriteGuardTests`, `TaskCommandsTests`, `CommentCommandsTests` (constructor/signature only), `DependencyConventionTests`
- Docs: `docs/architecture/auth.md`, `docs/domain/rule-coverage.md`, ADRs 0072, 0073, 0074; ADR 0046 and 0056 set to Accepted

## Decisions implemented

U3 (levels, guard, parity test), U4 (revocation, Refresh refuses inactive), B1 (`Auth.AdminRequired`), B3 (errors), B4 (guard + covered list,
`TaskWriteGuard` on it, `VisibleTo` kept), B6, B9 (ADR numbers).

## Guard API for WS1 / WS2

Namespace `TaskPilot.Domain.Projects.Access` (assembly Domain.Impl), registered scoped in `AddDomain`.

```csharp
public sealed class ProjectAccessGuard(IProjectRepository projects, ITaskItemRepository tasks, IProjectAccessService access)
{
    Task<Result<Project>> GetProjectAsync(ProjectId projectId, CancellationToken ct = default);      // fail: ProjectErrors.NotFound
    Task<Result<AccessibleTask>> GetTaskAsync(TaskItemId taskId, CancellationToken ct = default);    // fail: TaskErrors.NotFound
    Task<bool> CanAccessAsync(ProjectId projectId, CancellationToken ct = default);                  // current user
    Task<bool> CanUserAccessAsync(ProjectId projectId, UserId userId, CancellationToken ct = default); // another user
}
public sealed record AccessibleTask(TaskItem Task, Project Project);
public static class ProjectAccessCoverage { IReadOnlyDictionary<string, AccessEnforcement> Operations; } // enum Guard | VisibilityFilter
```

Missing and inaccessible give the same error. `TaskWriteGuard` exposes it as `.Access`. The guard does not refuse archived projects.

**Adding an operation to the covered list:** (1) the service loads its project/task via the guard; (2) add `["OperationId"] = AccessEnforcement.Guard`
to `ProjectAccessCoverage.Operations`; (3) delete it from `PendingProjectAccess` in `Api.Tests/Auth/AuthorizationParityTests.cs`
(WS2 owns GetProject, ListProjectAccess, ListProjectMembers there; the test fails while an implemented action is still pending).
Also: `ListTeams`/`GetTeam` are Authenticated (no guard; team visibility is WS2's rule). Administrator actions already carry the attribute:
WS1/WS2 only replace `NotImplementedYet()` bodies and must keep the attributes (the parity test checks).
`User.ChangeRole(newRole, activeAdminCount, now)` and `User.ChangePassword(newHash, now)` now take `now`.
New errors: `IdentityErrors.UserNotFound`, `PasswordPolicy`, `CurrentPasswordIncorrect`; `AuthErrors.TeamNotFound` (code `Common.NotFound`).

## Tests added

Domain.Tests +11 net over baseline (1080 -> 1092 after step 1; counts: UserSessionRevocation 9, RefreshAfterSessionChange 4, SharedIdentityErrors 6,
ProjectAccessGuard 10, ProjectAccessCoverage 2). Api.Tests 85 -> 101 (parity 6, truth table 6, handler 3, plus 1 existing-count shift).
Final: Domain.Tests 1092, Api.Tests 101, all passing.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (src) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean (after applying format once for line endings) |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1092 passed, Api.Tests 101 passed |
| web `npm run lint` / `typecheck` / `build` | pass |
| redocly lint | NOT RUN: contract unchanged |
| Playwright e2e | NOT RUN: needs the compose stack (forbidden by brief); behaviour of 3.1 endpoints unchanged by construction |

## DECISION items

- D1: the read services (`TaskQueries`, `BoardQueries`, `ProjectQueries`) stay on the SQL `ProjectVisibility` filter and were not migrated to the per-project guard: they resolve visibility inside one query (B4). Rejected: an extra guard call per read (double query).
- D2: `ProjectAccessCoverage` records `Guard` vs `VisibilityFilter` so reads are listed honestly.
- D3: `ProjectVisibility` cannot be tested directly (needs a DB provider; no new package, SQL Server tests are 3.8). The truth table pins guard and `Project.HasAccess`, which `VisibleTo` mirrors.
- D4: team not-found is `Common.NotFound` per projects.yaml; it lives in `AuthErrors.TeamNotFound` because `IdentityErrorsTests` requires the `Identity.` prefix. Rejected: relaxing that test.
- D5: `IdentityErrors.PasswordPolicy` is the same code as the old `AuthErrors.PasswordPolicy`, which is now an alias.
- D6: `TaskWriteGuard` constructor is now `(ProjectAccessGuard, IOptimisticUnitOfWork)`; three test constructor lines changed (plumbing only, no assertion changed).
- D7: `DependencyConventionTests` now also exempts the `Projects.Access` namespace (ADR 0074); the guard spans Projects, Identity and Tasks ports.
- D8: parity test also checks that pending actions are still 501 stubs and covered ones are not.
- D9: conventions.md already lists `CurrentPasswordIncorrect`, `PasswordPolicy`, `UserNotFound`; no conventions row was needed.

## Requests for changes outside owned files

- Lead: `docs/adr/README.md` index rows for 0072-0074; 0046 and 0056 status changed to Accepted there too if the index shows status.
- Lead: `docs/architecture/overview.md` request flow should mention the guard (U12; not in WS0 ownership).
- WS1: `AuthService`/`UserCommands` must call the new `ChangeRole`/`ChangePassword` signatures; `ChangeMyPassword` must clear the cookie.
- WS2: remove `GetProject`, `ListProjectAccess`, `ListProjectMembers` from the pending list when implemented.
