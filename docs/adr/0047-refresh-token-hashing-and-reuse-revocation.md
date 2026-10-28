# ADR 0047 - Refresh token storage, rotation and reuse revocation

- Status: Proposed
- Date: 2026-10-27

## Context
The domain already models refresh tokens (`User.IssueRefreshToken`, `RotateRefreshToken`, `RevokeAllRefreshTokens`, table `RefreshTokens`). The application must generate, hash and look them up.

## Decision
A refresh token is 32 random bytes (256 bits, `RandomNumberGenerator`) encoded base64url. Only its SHA-256 (upper-case hex) is stored in `RefreshToken.TokenHash`; the plain value exists only in the cookie. The lifetime is 7 days. Every `RefreshSession` rotates: the presented token is revoked with `ReplacedBy` set and a new one is issued. Presenting a revoked token answers 401 `Identity.TokenRevoked` and the application calls `RevokeAllRefreshTokens` for that user. Logout revokes all tokens of the cookie's owner (the domain has no single-token revocation) and is idempotent. Every 401 on refresh clears the cookie. Passwords are hashed with ASP.NET Core Identity's `PasswordHasher<T>`; an unknown email still verifies a dummy hash so timing does not reveal accounts, and unknown email, wrong password and inactive account all answer 401 `Identity.InvalidCredentials`.

## Options considered
- A slow KDF (PBKDF2/Argon2) for the token hash: rejected; the token is 256 random bits, so SHA-256 is enough and keeps the lookup an indexed equality.
- Revoking only the presented token on reuse: rejected; reuse means the family leaked, so the whole user is revoked.
- Pruning expired tokens: deferred; the table grows by one row per login or refresh.

## Consequences
A race of two concurrent refreshes with the same token ends the session of the user (one of them is a reuse). Logging out on one device logs out every device. Expired rows are never deleted until a cleanup job exists.
