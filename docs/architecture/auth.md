# Authentication and authorization

How the Api authenticates callers. The HTTP contract is [`docs/api/modules/identity.yaml`](../api/modules/identity.yaml) and [`docs/api/conventions.md`](../api/conventions.md) section 3; decisions are ADRs [0032](../adr/0032-refresh-token-cookie-transport.md), [0033](../adr/0033-404-over-403-for-inaccessible-resources.md) and [0046](../adr/0046-jwt-hs256-access-token-and-configuration-keys.md) to [0050](../adr/0050-auth-rate-limiting.md).

## Where the code lives

| Piece | Project / path |
|---|---|
| `AuthService` (login, refresh, logout, get-me as `Result<T>`), `BootstrapAdminService`, ports `IPasswordHasher`, `IRefreshTokenGenerator`, `IAccessTokenIssuer`, `ICurrentUser`, `IProjectAccessService` | Domain `Identity/Auth` |
| `PasswordHasher<T>` adapter, SHA-256 token hasher and random generator, `ProjectAccessService`, `DemoDataSeeder` | Infrastructure `Identity`, `Seeding` |
| JWT issuer and bearer validation, policies, rate limiter, cookie helper, `CurrentUser`, `BootstrapHostedService` | Api `Auth` |
| `Result` to ProblemDetails mapping | Api `Http/ResultExtensions.cs` |
| Controllers | Api `Controllers/Identity/AuthController.cs`, `MeController.cs` |

The domain never reads the clock: the controller passes `now` to `AuthService`.

## Flows

```mermaid
sequenceDiagram
    participant B as Browser
    participant A as Api
    participant D as Database
    B->>A: POST /auth/login {email, password}
    A->>D: user by email (+ refresh tokens)
    A->>A: verify hash (dummy hash if unknown email)
    A->>D: IssueRefreshToken(sha256(token), now+7d)
    A-->>B: 200 {accessToken, expiresIn 900, user} + Set-Cookie tp_refresh
    Note over B,A: wrong password, unknown email, inactive user: same 401 Identity.InvalidCredentials

    B->>A: POST /auth/refresh (cookie, X-Requested-With)
    A->>D: user by sha256(cookie)
    alt token active
        A->>D: RotateRefreshToken: old revoked (ReplacedBy), new issued
        A-->>B: 200 new accessToken + new cookie
    else token already revoked (reuse)
        A->>D: RevokeAllRefreshTokens(user)
        A-->>B: 401 Identity.TokenRevoked + clearing cookie
    else missing / unknown / expired / inactive owner
        A-->>B: 401 Auth.RefreshTokenMissing / Identity.TokenNotFound / TokenExpired / UserInactive + clearing cookie
    end

    B->>A: POST /auth/logout (cookie, X-Requested-With)
    A->>D: RevokeAllRefreshTokens(owner), if any
    A-->>B: 204 + clearing cookie (always, idempotent)

    B->>A: GET /me (Authorization: Bearer)
    A->>A: validate signature, issuer, audience, lifetime
    A-->>B: 200 MeDto, or 401 Auth.Unauthenticated / Auth.AccessTokenExpired
```

## Tokens and cookie

| | Access token | Refresh token |
|---|---|---|
| Form | JWT, HS256 | opaque, 32 random bytes, base64url |
| Lifetime | 15 minutes (`expiresIn` 900) | 7 days, rotated on every use |
| Claims | `sub` (user id), `role` (`Admin` or `Member`), `jti`, `iss`, `aud`, `iat`, `nbf`, `exp` | none |
| Transport | response body; `Authorization: Bearer`; kept in memory by the web app | cookie `tp_refresh`: HttpOnly, SameSite=Strict, `Path=/api/v1/auth`, `Max-Age` until expiry, Secure outside Development |
| Storage | not stored | SHA-256 hex in `RefreshTokens.TokenHash` |
| Validation | issuer, audience, lifetime, HS256 only, clock skew 30 s | lookup by hash, `Rotate` rules of the aggregate |
| Configuration | `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey` (at least 32 bytes, startup fails otherwise) | none |

`RefreshSession` and `Logout` require `X-Requested-With: TaskPilot`; a missing or different value is 400 `Validation.Failed` (`errors.xRequestedWith`).

## Authorization

Four levels, one per `x-authz` value of the contract ([ADR 0072](../adr/0072-authorization-levels-and-parity-test.md)):

| Level | Mechanism | Failure |
|---|---|---|
| Anonymous | `[AllowAnonymous]` on Login, RefreshSession, Logout; `.AllowAnonymous()` on `/health` and `/openapi` | none |
| Authenticated | fallback policy `RequireAuthenticatedUser` (no attribute) | 401 `Auth.Unauthenticated`, or `Auth.AccessTokenExpired` when the token only expired |
| Administrator | `[Authorize(Policy = AuthPolicies.AdminOnly)]` on the action (claim `role = Admin`) | 403 problem+json `Auth.AdminRequired` (a known caller, not a resource lookup) |
| ProjectAccess | authenticated plus the per-project check of the application service through `ProjectAccessGuard` | 404 with the resource's code (`Projects.NotFound`, `Tasks.NotFound`), as for a missing resource |

**The guard.** `ProjectAccessGuard` (Domain.Impl, `Projects/Access`, [ADR 0074](../adr/0074-project-access-guard-generalisation.md)) is the
only per-resource check: an Admin reaches every existing project, a Member needs a team granted on the project. It is evaluated per request
from the database, so a revoked grant or a removed team member applies on the next request. List reads cannot call a per-project guard; the
stores filter in SQL with `ProjectVisibility.VisibleTo` (ADR 0053), which expresses the same rule (pinned by a truth-table test).
`ProjectAccessCoverage` (same folder) lists the ProjectAccess operations that really enforce it and how (`Guard` or `VisibilityFilter`).

**404 vs 403.** Reads and writes on a resource the caller cannot see answer 404 ([ADR 0033](../adr/0033-404-over-403-for-inaccessible-resources.md)),
never 403, so existence is not disclosed. 403 exists only for Administrator operations.

**Parity test.** `AuthorizationParityTests` (Api.Tests) matches the 64 operations of `Fixtures/openapi.bundled.json` to controller actions by
route name and asserts the effective level equals `x-authz`; ProjectAccess operations must be in `ProjectAccessCoverage` or in the test's
explicit pending list (with the owning task). Regenerate the fixture whenever `docs/api` changes (command in the contract notes).

**Token revocation** ([ADR 0073](../adr/0073-refresh-token-revocation-on-role-and-password-change.md)):

| Event | Refresh tokens |
|---|---|
| Role really changes | all revoked |
| Role set to the same value | untouched |
| Password changes | all revoked |
| Deactivate | all revoked; refresh and login then refuse the user |
| Reactivate | not restored |

**Residual risk (accepted).** There is no per-request user lookup: a deactivated or demoted user keeps the rights of the access token they
already hold for up to 15 minutes. Project grants are not affected (checked per request).

| Other rule | Mechanism | Failure |
|---|---|---|
| Login and refresh abuse | fixed window per IP: login 10 per minute, refresh/logout 60 per minute | 429 `Http.TooManyRequests` with `Retry-After` |

`ICurrentUser { UserId, Role }` is read from the validated token's claims (`CurrentUser` in the Api); it throws outside an authenticated request.

## Bootstrap and demo data

`BootstrapHostedService` runs in the background after start: administrator from `Admin__Email` / `Admin__Password` when no active administrator exists, then, if `Seed__DemoData=true`, the demo team, projects and tasks. It retries with backoff while the schema is not ready. See [ADR 0049](../adr/0049-bootstrap-admin-and-demo-seeding.md).

## Configuration

| Variable | Purpose | Default |
|---|---|---|
| `Jwt__Issuer`, `Jwt__Audience` | token claims | `taskpilot-api`, `taskpilot-web` (appsettings) |
| `Jwt__SigningKey` | HS256 key, at least 32 bytes | none: the Api refuses to start |
| `Admin__Email`, `Admin__Password` | bootstrap administrator | unset: skipped with a warning |
| `Seed__DemoData`, `Seed__DemoPassword` | demo data switch and shared member password | `false`; password falls back to `Admin__Password` |
| `RateLimiting__Login__PermitLimit`, `RateLimiting__Login__WindowSeconds` | login limiter | 10, 60 |
| `RateLimiting__Refresh__PermitLimit`, `RateLimiting__Refresh__WindowSeconds` | refresh/logout limiter | 60, 60 |
| `RateLimiting__Password__PermitLimit`, `RateLimiting__Password__WindowSeconds` | `ChangeMyPassword` limiter, per user (task 3.2 review 1 #3) | 5, 60 |
