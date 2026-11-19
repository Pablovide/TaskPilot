# WS1 report - Users and me (task 3.2)

Branch: `Pablovide/feat-users-rbac-ws1` (from the integrated base e7c8f43 / d218840). Not pushed.

## Summary

CreateUser, ListUsers, GetUser, ChangeUserRole, DeactivateUser, ReactivateUser (Administrator) and ChangeMyPassword (Authenticated) are
implemented end to end: `UserCommands` + `UserQueries` in Domain.Impl, `IUserReadStore` port + EF `UserReadStore`, thin controllers, `501`
removed from the 7 operations. The `[Authorize(Policy = AdminOnly)]` attributes were kept.

## Files

- Domain.Contracts: `Identity/Queries/{IUserReadStore,UserReadModel,UserReadPage}.cs`
- Domain.Impl: `Identity/Users/{UserCommands,UserQueries,UserCommandErrors}.cs`; `DomainServiceCollectionExtensions.cs` (2 registration lines, B5)
- Infrastructure.Impl: `Queries/UserReadStore.cs`; `Queries/QueriesServiceCollectionExtensions.cs` (1 line, B5)
- Api: `Controllers/Admin/UsersController.cs`, `Controllers/Identity/MeController.cs`, `Contracts/Admin/{UserMappings,UserErrorFields}.cs`,
  `Contracts/Admin/CreateUserRequest.cs`, `Contracts/Identity/ChangePasswordRequest.cs`
- Tests: `Domain.Tests/Identity/Users/Commands/UserCommandsTests.cs`, `.../Queries/UserQueriesTests.cs`, `Api.Tests/Http/UsersHttpTests.cs`

## Decisions implemented

U1, U2, U4 (ChangeMyPassword revokes every session through `User.ChangePassword`, 204, `tp_refresh` cleared with `RefreshCookie.Clear`),
U5 (email unique case-insensitive via normalised `Email`, name 1-100, password 12-128, LastAdmin, self-demotion/deactivation allowed unless
LastAdmin), U8 (no 501), B1 (codes), B10, B12 (`now` is a parameter; controllers read `TimeProvider`).

## Tests added

Domain.Tests 1092 -> 1140 (+48: UserCommands 40 cases incl. theory rows, UserQueries 12 incl. theory rows, counted by the runner).
Api.Tests 101 -> 117 (+16). Every service method has success and each error branch (404, 409, 400 validation, LastAdmin, self-demotion
allowed, revocation observed on the user's refresh tokens). Cookie clearing: Max-Age 0, Path, HttpOnly, SameSite=Strict, Secure outside Development,
and no Set-Cookie on a failed change.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (src) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1140 passed, Api.Tests 117 passed (includes the parity test) |
| web `npm run lint` / `typecheck` / `build` | NOT RUN: web untouched and `node_modules` absent in this worktree |
| Playwright e2e | NOT RUN: needs the compose stack (forbidden by the brief) |

## DECISION items

- D1: ListUsers order is `createdAt` then `id`, as the published contract (`admin.yaml`) says, not "display name then id" of U5; runtime and contract must agree. Rejected: ordering by display name (would need a contract change).
- D2: Filters `role` and `isActive` are implemented because the contract defines them.
- D3: GetUser returns the contract's `User` schema, which has no `teams`; U5 says GetUser returns the user's teams. Not invented (see Requests).
- D4: Cursor is the same opaque base64 offset (`o:<n>`) as `TaskQueries`; a malformed cursor is 400 `Validation.Failed` with `errors.cursor` (own `UserCommandErrors.CursorInvalid`, not the `Tasks.*` code). Own `UserReadPage` type because `DependencyConventionTests` forbids Identity using Tasks types.
- D5: ChangeMyPassword lives in `UserCommands` (shares hasher, policy, repository), not `AuthService`.
- D6: Check order on ChangeMyPassword: current password (400 `CurrentPasswordIncorrect`, `errors.currentPassword`) then policy (400 `PasswordPolicy`, `errors.newPassword`). An inactive or unknown caller gets 401.
- D7: `[StringLength]` removed from `CreateUserRequest.Password` and `ChangePasswordRequest.NewPassword`: otherwise model binding answered `Validation.Failed` and the contract's `Identity.PasswordPolicy` was unreachable. The service owns 12..128.
- D8: Undefined role value is 400 `Validation.Failed` (`errors.role`) as a backstop; JSON binding normally rejects it first.
- D9: ADR 0075 not written (no architectural choice beyond the above).

## Requests for changes outside owned files

- Lead (contract): add `teams` (id + name) to the `User` schema if GetUser must return the user's teams (U5); until then it is not returned. The ordering sentence in U5 conflicts with `admin.yaml` (D1): confirm the contract.
- Lead: a concurrent duplicate-email create hits the unique index and surfaces as 500 (no `DbUpdateException` mapping exists in `EfUnitOfWork`); optional hardening.
- Lead: `docs/api/coverage.md` implementation status for the 7 operations.
