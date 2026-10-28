# WS1 - Auth backend (agent: Claude Code)

Branch `feat/walking-skeleton-ws1` from `feat/walking-skeleton`. First read `docs/orchestration/walking-skeleton/contract.md` fully
(autonomy rules, D1-D11, amendments A1-A7, shared rules). This brief adds only your scope.

## You OWN (exclusive)

- Domain: `src/TaskPilot.Domain/Identity/**` additions and the `Common` pieces needed for auth (ports such as `IAccessTokenIssuer`,
  `IRefreshTokenGenerator`/hasher, `IPasswordHasher` port, `IClock` only if absent; check `Common/` first and reuse), a Domain
  application service `Identity/Auth/AuthService` (login, refresh, logout, get-me as `Result<T>`), bootstrap-admin and demo-seed
  application logic, and tests in `src/TaskPilot.Domain.Tests/Identity/**` (or the existing folder convention).
- Api: new `src/TaskPilot.Api/Auth/**` (JWT bearer wiring, authorization policies, rate limiter, cookie helper, `AuthServiceCollectionExtensions`),
  the shared Result->HTTP helper `src/TaskPilot.Api/Http/ResultExtensions.cs` (ProblemDetails per ADR 0031 and
  `docs/api/conventions.md` section 2: `ErrorType` -> status, `code`, `traceId`, `application/problem+json`; 5xx never leaks), the
  controllers `Controllers/Identity/AuthController.cs` and `MeController.cs`, `Contracts/Identity/**` (additive only), the
  `Program.cs` auth / rate-limit / authorization section (one line `builder.Services.AddTaskPilotAuth(...)` + `app.UseAuthentication()`),
  hosted bootstrap service (`BootstrapHostedService` runs admin bootstrap then demo seeding, after the schema exists: tolerate DB
  not ready with bounded retry/backoff, log, never crash the host forever).
- Infrastructure: `src/TaskPilot.Infrastructure/Identity/**` (adapters: `PasswordHasher<User>` based hasher, JWT issuer, SHA-256 refresh
  token hasher + secure random generator) and `Seeding/**` (demo data writer through the repositories/unit of work). Persistence
  configs for the already modelled `RefreshTokens` need no change (A2).
- `docs/architecture/auth.md` (flow diagram Mermaid: login, refresh rotation, reuse detection, logout; policy table; token/cookie
  table) and ADRs 0046-0050 (suggested: JWT HS256 + 15 min and configuration keys; refresh rotation + reuse revocation as already
  modelled; authorization policies by role + project membership; bootstrap admin and demo seeding; login rate limiting parameters).
  Do not edit `docs/adr/README.md`.
- `docs/orchestration/walking-skeleton/ws1-report.md`.

## Work

1. Implement `Login` (`POST /api/v1/auth/login`), `RefreshSession`, `Logout`, `GetMe` exactly per `docs/api/modules/identity.yaml`
   and the existing stubs: success `AuthSession { accessToken, tokenType "Bearer", expiresIn 900, user }`, `Set-Cookie: tp_refresh`
   (HttpOnly, SameSite=Strict, `Path=/api/v1/auth`, Secure unless Development, Max-Age 7 days), `X-Requested-With: TaskPilot`
   enforced on RefreshSession and Logout (400/403 per the contract), 401 clears the cookie. Wrong email vs wrong password are
   indistinguishable (same 401, constant-ish work: hash a dummy on unknown email). Inactive user cannot log in.
2. JWT: HS256, 15 min, claims `sub` (user id), `role` (global role), `jti`; validate issuer, audience, lifetime (ClockSkew <= 30s),
   key from `Jwt__*`; fail fast at startup if the key is shorter than 32 bytes outside tests.
3. Authorization: default fallback policy = authenticated user; `[AllowAnonymous]` on Login/RefreshSession/Logout and `/health`;
   policies `AdminOnly` and a project-membership requirement/helper usable by WS2's project/board endpoints (WS2 consumes
   `IProjectAccessService` / `ICurrentUser` from your Domain/Api code: define `ICurrentUser { UserId, Role }` in Domain and an Api
   implementation over `HttpContext` EARLY and commit it as a small first commit so WS2 can mirror its shape; the lead merges you first).
4. Rate limiting: built-in `AddRateLimiter` fixed/sliding window on Login (and RefreshSession), partitioned by client IP, 429 as
   ProblemDetails with `Retry-After`; limits configurable (`RateLimiting__Login__PermitLimit`, default 10 per minute).
5. Bootstrap admin from `Admin__Email` / `Admin__Password` when no administrator exists (idempotent; log a warning, never the
   password; skip with a warning if unset). Demo seed only when `Seed__DemoData=true`: one team, 3 projects, members with roles, the
   AI Agent actor as the domain defines it, ~12 tasks across Backlog/ToDo/Doing/Review/Done, one assigned to the AI Agent, one
   blocked, scores set. Idempotent by natural key (project key / team name). Use the domain factories so invariants hold.
6. appsettings: `Seed:DemoData=false` default; no secrets in the repo (dev key only through `.env.example`, which WS5 owns: list the
   variable names you need under "Requests for changes outside owned files").
7. Tests: login success/wrong password/unknown email/inactive, refresh rotation, reuse revokes all, logout, token claims and expiry,
   hasher round trip, bootstrap idempotency, seed idempotency. Pure logic in Domain.Tests (A7); adapters with in-memory fakes.

## Acceptance

Commands of the shared rules pass (0 warnings, format clean, all tests incl. the 854 existing). With the Api unit tests or a
documented manual check (LocalDB / `dotnet run` if SQL is available, else NOT RUN) the six auth responses match the contract.
