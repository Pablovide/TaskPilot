# Auth flows

Operations: `Login`, `RefreshSession`, `Logout`, `GetMe` ([`../modules/identity.yaml`](../modules/identity.yaml)). Rules: R3, ADR 0032.
Domain: `User.IssueRefreshToken`, `User.RotateRefreshToken`, `User.RevokeAllRefreshTokens` (`src/TaskPilot.Domain.Contracts/Identity/Users`).
Only a hash of the refresh token is stored (`RefreshToken.TokenHash`); the raw value exists only in the cookie.

## Login

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    Web->>Api: Login {email, password}
    Api->>SQL: GetByEmailAsync(email)
    SQL-->>Api: User (or none)
    Note over Api: verify password hash (application concern)
    alt unknown email, wrong password or inactive user
        Api-->>Web: 401 Identity.InvalidCredentials (same body for all three)
    else valid
        Api->>Domain: User.IssueRefreshToken(tokenHash, expiresAt, now)
        Domain-->>Api: RefreshToken
        Api->>SQL: UpdateAsync(user), commit
        Api-->>Web: 200 {accessToken, expiresIn, user} + Set-Cookie tp_refresh (HttpOnly, Secure, SameSite=Strict, Path=/api/v1/auth)
    end
```

## Refresh rotation

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    Web->>Api: RefreshSession (cookie tp_refresh, X-Requested-With)
    Api->>SQL: GetByRefreshTokenHashAsync(hash)
    alt cookie missing or hash unknown
        Api-->>Web: 401 Auth.RefreshTokenMissing / Identity.TokenNotFound + clear cookie
    else owner found
        Api->>Domain: User.RotateRefreshToken(tokenId, newHash, newExpiresAt, now)
        alt Identity.TokenRevoked (reuse)
            Domain-->>Api: Failure TokenRevoked (nothing changed)
            Api->>Domain: User.RevokeAllRefreshTokens(now)
            Api->>SQL: UpdateAsync(user), commit
            Api-->>Web: 401 Identity.TokenRevoked + clear cookie (family dead, log in again)
        else Identity.TokenExpired or Identity.UserInactive
            Domain-->>Api: Failure
            Api-->>Web: 401 + clear cookie
        else rotated
            Domain-->>Api: replacement RefreshToken (old.ReplacedBy = replacement.Id, old revoked)
            Api->>SQL: UpdateAsync(user), commit
            Api-->>Web: 200 {accessToken, expiresIn, user} + Set-Cookie tp_refresh (new value)
        end
    end
```

Reuse detection works because a rotated token stays in the table with `RevokedAt` and `ReplacedBy`. Presenting it again (a stolen
copy, or a lost response retried) returns `Identity.TokenRevoked`; the application then revokes every token of the user, so both
the attacker and the legitimate client must log in again. To avoid logging out a client that merely retried after a network error,
the Web client must not retry `RefreshSession` automatically on a network failure and single-flights the call (one refresh in
flight per tab; tabs coordinate with a lock).

## Logout

```mermaid
sequenceDiagram
    participant Web
    participant Api
    participant Domain
    participant SQL as PostgreSQL
    Web->>Api: Logout (cookie tp_refresh, X-Requested-With)
    Api->>SQL: GetByRefreshTokenHashAsync(hash)
    opt owner found
        Api->>Domain: User.RevokeAllRefreshTokens(now)
        Api->>SQL: UpdateAsync(user), commit
    end
    Api-->>Web: 204 + Set-Cookie tp_refresh cleared
```

DECISION: the domain cannot revoke a single token (`RefreshToken.Revoke` is internal), so logout ends all sessions of the user. The
access token already issued remains valid until it expires (at most 15 minutes); the Web client discards it.

## Expired access token

```mermaid
sequenceDiagram
    participant Web
    participant Api
    Web->>Api: GetMe (Authorization: Bearer expired)
    Api-->>Web: 401 Auth.AccessTokenExpired
    Web->>Api: RefreshSession (cookie)
    Api-->>Web: 200 new accessToken + rotated cookie
    Web->>Api: GetMe (Authorization: Bearer new)
    Api-->>Web: 200 Me
    Note over Web,Api: If RefreshSession answers 401, the Web client clears its state and routes to the login page.
```

Concurrent requests that all get 401 share one `RefreshSession` call and replay afterwards. A deactivated user (`DeactivateUser`)
gets 401 `Identity.UserInactive` on the next request because the bearer middleware re-checks `IsActive`, and every refresh token was
revoked by `User.Deactivate`.
