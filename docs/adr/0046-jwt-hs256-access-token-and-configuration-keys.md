# ADR 0046 - JWT HS256 access token and configuration keys

- Status: Accepted
- Date: 2026-10-27

## Context
The contract (R3, ADR 0032) fixes a short-lived JWT access token returned in the body. The walking skeleton needs the concrete algorithm, lifetime, claims and where the key comes from.

## Decision
Access tokens are JWTs signed with HS256, valid 15 minutes (`expiresIn` 900), with claims `sub` (user id), `role` (`Admin` or `Member`) and `jti`. Issuer, audience and key come from configuration: `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey`. The Api validates issuer, audience, lifetime, signature and algorithm (HS256 only) with a clock skew of 30 seconds, and refuses to start when the key is shorter than 32 bytes or issuer/audience are empty. Inbound claim mapping is off, so claims keep their JWT names. No key is committed; only the dev placeholder in `.env.example`. The issuer lives in the Api project because the JWT packages are referenced only there.

## Options considered
- RS256 with a key pair: rejected for now; one Api instance signs and verifies, so a shared secret is enough and needs no key distribution.
- Longer lifetime: rejected; the refresh cookie already gives continuity and a short token limits a leak.
- Checking the user in the database on every bearer request: rejected for the skeleton; `GetMe` and the refresh flow check `IsActive`, so a deactivated user loses access within 15 minutes.

## Consequences
Rotating the key logs everybody out (access tokens die, refresh tokens keep working and mint new ones). Moving to asymmetric keys later changes only the issuer and the validation parameters. A deactivated user keeps a valid access token for up to 15 minutes on endpoints other than `GetMe`.
