# WS1 report - Auth backend

Branch `Pablovide/feat-walking-skeleton-ws1` (from `feat/walking-skeleton`). Nothing pushed.

## Summary

`Login`, `RefreshSession`, `Logout` and `GetMe` are implemented on the existing `/api/v1` routes and DTOs: JWT HS256 (15 min), opaque 256-bit refresh token stored as SHA-256, rotated on every use with family revocation on reuse, cookie `tp_refresh` (HttpOnly, SameSite=Strict, `Path=/api/v1/auth`, Secure outside Development). The fallback policy protects every other endpoint, `AdminOnly` exists, login/refresh are rate limited, errors go through one `Result` to ProblemDetails mapping, and a background service bootstraps the administrator and (when `Seed__DemoData=true`) the demo data. The six auth behaviours were checked against the real Api and a scratch SQL Server LocalDB database (schema from `db/init/010-schema.sql`); no migration or schema change was needed.

## Files

Domain (`src/TaskPilot.Domain/Identity/Auth/`): `ICurrentUser`, `IProjectAccessService`, `AuthErrors`, `IPasswordHasher`, `IRefreshTokenGenerator`, `IAccessTokenIssuer`, `AccessToken`, `AuthOptions`, `AuthSessionResult`, `AuthService`, `BootstrapAdminService`, `BootstrapAdminOutcome`. `DomainServiceCollectionExtensions.cs` registers the services.

Infrastructure: `Identity/IdentityPasswordHasher`, `Sha256RefreshTokenGenerator`, `ProjectAccessService`, `IdentityServiceCollectionExtensions` (one line added in `InfrastructureServiceCollectionExtensions.cs`), `Seeding/DemoDataSeeder`, `DemoSeedOutcome`.

Api: `Auth/` (`AuthServiceCollectionExtensions` with `AddTaskPilotAuth` and `UseTaskPilotAuth`, `JwtOptions`, `JwtAccessTokenIssuer`, `AuthClaims`, `AuthPolicies`, `CurrentUser`, `RefreshCookie`, `ProblemAuthorizationResultHandler`, `BootstrapHostedService`), `Http/` (`ResultExtensions`, `ProblemResponses`, `RequestedWithHeader`, `ApiLog`), `Contracts/Identity/IdentityMappings.cs`, `AuthController`, `MeController`, `Program.cs` (3 lines: `AddTaskPilotAuth`, `UseTaskPilotAuth`, and `.AllowAnonymous()` on `/health` and `MapOpenApi`), `appsettings.json` (`Jwt` issuer/audience, `Seed:DemoData=false`).

Tests: `src/TaskPilot.Domain.Tests/Identity/Auth/` (fakes, `AuthServiceTests`, `BootstrapAdminServiceTests`), `DomainServiceCollectionExtensionsTests` updated; pending project files in `src/TaskPilot.Api.Tests/` (see below).

Docs: `docs/architecture/auth.md`, ADRs 0046-0050.

## Decisions implemented

D3 (all of it: operations, errors via one helper, JWT, refresh cookie, `PasswordHasher<T>`, rate limiter, policies, bootstrap admin, demo seed), D10 (no package added), A1 (routes/DTOs unchanged, no DTO change, so `docs/api/**` untouched), A2 (no new refresh model, no migration), A3 (ADRs 0046-0050, status Proposed), A5 (one registration extension per layer, minimal lines in shared files), A6 (`[ProblemResponse(501)]` attributes left as they were), A7 (see Requests).

## Tests added

- Domain.Tests, 23 new (877 total, was 854): login success / wrong password / unknown email (same error, one hash verification) / inactive / malformed email; refresh rotation (old revoked and linked), reuse revokes the family (including the legitimate newer token), missing / unknown / expired / inactive owner; logout revokes all, idempotent for missing / unknown / revoked; get-me active / unknown / inactive; bootstrap creates, is idempotent, rejects bad config and a taken email; `AddDomain` registrations.
- Pending project `src/TaskPilot.Api.Tests/` (36 tests, all green when run with a temporary csproj, then removed): `DemoDataSeederTests` (all five columns, AI Agent assignee, blocked task, scores via refinement proof, per-project numbering, idempotent, admin missing), `ProjectAccessServiceTests`, `IdentityAdaptersTests` (hasher round trip and salting, token length/uniqueness/hash), `JwtAccessTokenIssuerTests` (claims `sub`/`role`/`jti`, 15 min lifetime, HS256, expired and wrong-key rejected, short key fails fast), `ResultMappingTests` (status mapping table, 5xx does not leak the domain code, `X-Requested-With`, cookie attributes). Not compiled by the solution because the project has no csproj (lead-only); `TaskPilot.Api.Tests.csproj.proposed` is ready to rename.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean (exit 0) |
| `dotnet test TaskPilot.slnx -c Release` | 877 passed, 0 failed (854 existing + 23 new) |
| Pending `TaskPilot.Api.Tests` with a temporary csproj | 36 passed (csproj and generated files removed afterwards) |
| Real Api on LocalDB (`dotnet run`, Development, env vars `Jwt__SigningKey`, `Admin__*`, `Seed__DemoData=true`) | bootstrap admin created and demo data seeded on first start; Login 200 with `tp_refresh` cookie, bad password and unknown email both 401 `Identity.InvalidCredentials`, malformed email 400 `Identity.EmailInvalid`; `GetMe` 200, no token / garbage token 401 `Auth.Unauthenticated`; refresh without header 400 `Validation.Failed`, without cookie 401 `Auth.RefreshTokenMissing`, rotation 200, reuse of the old token 401 `Identity.TokenRevoked` with clearing cookie and the newer token also dead; logout 204 with clearing cookie; `/health` anonymous 200; stub endpoints 401 anonymous, 501 authenticated; login limiter returned 429 `Http.TooManyRequests` with `Retry-After: 60` after the permit limit |
| Secure flag, expired-token code `Auth.AccessTokenExpired`, `AdminOnly` 403 | NOT RUN against the live Api (Development run is not Secure; no admin endpoint is implemented yet). Cookie flags and expiry validation are covered by the pending unit tests |
| Docker / compose | NOT RUN (daemon down, not in scope) |
| Web | not touched |

## DECISION items

1. Domain 401s: the domain has no `Unauthenticated` kind, so `AuthErrors` use `Forbidden` and the Api maps a fixed code set to 401 (conventions 2.2). Rejected: adding an `ErrorType` (changes the Domain model for everyone).
2. The Domain convention tests forbid cross-module types and clock reads in the Domain, so the brief's Domain-side `DemoDataSeeder` and `ProjectAccessService` live in Infrastructure, and `AuthService` / `BootstrapAdminService` take `now` from the caller. `IProjectAccessService` only exposes `CanAccessAsync(ProjectId)` (no `Project` in its signature).
3. JWT issuer is in the Api (JWT packages only exist there, D10).
4. Admin reaches every existing project; Member needs a team with access (ADR 0048).
5. Inactive-user check on bearer requests happens in `GetMe` only, not in the JWT pipeline: other endpoints honour a deactivated user for up to 15 minutes (ADR 0046).
6. Logout ends all sessions of the user (domain only exposes revoke-all) and clears the cookie even when the token was unknown.
7. Seed gate is the team name `Demo Team` (no lookup by name in the repository port); one `SaveChanges` makes it atomic. Demo members use `Seed__DemoPassword`, default the admin password. No `AgentRun` rows are created for the AI Agent task.
8. Rate limiting: login 10/min and refresh+logout 60/min, per IP, configurable. Behind the Next rewrite all browsers share the web container's IP; forwarded headers are not trusted (not in scope).
9. Model-binding failures now use the contract shape (`Validation.Failed` + `errors`, header reported as `xRequestedWith`) through `ApiBehaviorOptions.InvalidModelStateResponseFactory`; this is global, not only for the auth controllers. A global exception handler returns 500 `Common.Unexpected` without leaking.
10. Bootstrap runs as a background service (bounded retry: 12 attempts, 2 s doubling to 30 s) so `/health` answers while SQL Server starts.
11. `Program.cs` needed three lines (registration, `UseTaskPilotAuth`) plus `.AllowAnonymous()` on `/health` and `MapOpenApi`, because the fallback policy would otherwise block them.
12. The project-membership requirement of the brief is the `IProjectAccessService` helper, not an `IAuthorizationRequirement` (ADR 0048).
13. `ChangeMyPassword` stays 501 (not in the slice).

## Requests for changes outside owned files

- Lead (test project): create `src/TaskPilot.Api.Tests/TaskPilot.Api.Tests.csproj` from the `.proposed` file next to the tests (add it to `TaskPilot.slnx`, generate its `packages.lock.json`; it links the fakes from `Domain.Tests`). Until then those 36 tests do not run in CI.
- WS5 (`.env.example` and compose, Api service environment): `Jwt__Issuer=taskpilot-api`, `Jwt__Audience=taskpilot-web`, `Jwt__SigningKey=<dev placeholder of at least 32 bytes>`, `Admin__Email`, `Admin__Password`, `Seed__DemoData=true`, optional `Seed__DemoPassword`, optional `RateLimiting__Login__PermitLimit` and `RateLimiting__Refresh__PermitLimit`. The Api container needs `ConnectionStrings__TaskPilot` and must start after the schema (the bootstrap retries, so `depends_on` on `db-init` is enough).
- WS2: use `IProjectAccessService.CanAccessAsync` and `ICurrentUser` (registered scoped), answer a denial with `AuthErrors.ProjectNotFound` through `error.ToProblem(HttpContext)`, which gives the same 404 as a missing project. Use `result.ToActionResult(HttpContext, ...)` from `TaskPilot.Api.Http`.
- WS4 (web): `RefreshSession` and `Logout` need header `X-Requested-With: TaskPilot`; the cookie is only sent to `/api/v1/auth/*`. Demo logins: the bootstrap admin, plus `ada@taskpilot.example` and `grace@taskpilot.example` with `Seed__DemoPassword`.
- Lead (rate limit behind proxy): consider trusting `X-Forwarded-For` from the web container if the shared-IP limit hurts.
- Lead (`docs/adr/README.md`): index ADRs 0046-0050 (Proposed).
