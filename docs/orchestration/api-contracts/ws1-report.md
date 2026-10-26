# WS1 report: conventions, identity, admin

## Summary

Wrote the API conventions (R1-R14 expanded, error mapping against the real `ErrorType`), the identity and admin OpenAPI 3.1 modules
(14 operations), the auth flows with Mermaid diagrams and ADRs 0030-0034. Both modules lint with 0 errors and 0 warnings. Design
only: no `src/` or `web/` changes.

## Files

- `docs/api/conventions.md`
- `docs/api/modules/identity.yaml`, `docs/api/modules/admin.yaml`
- `docs/api/flows/auth.md`
- `docs/adr/0030-rest-style-and-url-versioning.md` (Accepted), `0031-problem-details-and-error-code-mapping.md` (Accepted),
  `0032-refresh-token-cookie-transport.md` (**Proposed**), `0033-404-over-403-for-inaccessible-resources.md` (Accepted),
  `0034-contract-first-openapi.md` (Accepted)
- `docs/orchestration/api-contracts/ws1-report.md`

## Decisions implemented

| R-id | Where |
|---|---|
| R1 | conventions 1, ADR 0030, every operation (tags, x-moscow, x-domain-command, x-authz) |
| R2 | conventions 2, ADR 0031, Problem responses everywhere |
| R3 | identity.yaml, flows/auth.md, ADR 0032 (Proposed) |
| R4 | `x-authz` on all operations, conventions 3, ADR 0033 |
| R5, R6, R7, R8, R9, R13 | conventions 4-7, 9 (rules for other workstreams); R9 applied to `ListUsers` |
| R10 | admin.yaml: `apiKey` writeOnly, `hasApiKey` readOnly, `TestAiProvider` |
| R11, R12 | not in scope (WS4 / WS3) |
| R14 | conventions 11, ADR 0034 |

## Operations

| operationId | Method | Path | x-moscow | x-domain-command |
|---|---|---|---|---|
| Login | POST | /auth/login | must | User.IssueRefreshToken |
| RefreshSession | POST | /auth/refresh | must | User.RotateRefreshToken |
| Logout | POST | /auth/logout | must | User.RevokeAllRefreshTokens |
| GetMe | GET | /me | must | query |
| ChangeMyPassword | PUT | /me/password | should | User.ChangePassword |
| CreateUser | POST | /admin/users | must | User.Create |
| ListUsers | GET | /admin/users | must | query |
| GetUser | GET | /admin/users/{userId} | must | query |
| ChangeUserRole | PUT | /admin/users/{userId}/role | must | User.ChangeRole |
| DeactivateUser | POST | /admin/users/{userId}/deactivation | must | User.Deactivate |
| ReactivateUser | POST | /admin/users/{userId}/reactivation | should | User.Reactivate |
| GetAiProvider | GET | /admin/ai-provider | must | query |
| ConfigureAiProvider | PUT | /admin/ai-provider | must | AiProviderConfig.Update (Configure on first call) |
| TestAiProvider | POST | /admin/ai-provider/test | should | query |

## Domain commands NOT exposed and why

- `User.CreateInitialAdmin`: bootstrap by the seeding step; no admin exists to call an API (domain DECISION).
- Team commands in `IdentityErrors` (team name, members): team management belongs to the projects workstream (WS2), not user admin.
- No domain command edits a user's email or display name, so `UpdateUser` exposes only role and active state (as sub-resources).
- Single refresh-token revocation: `RefreshToken.Revoke` is internal; only `RevokeAllRefreshTokens` is reachable.

## Lint result

`npx @redocly/cli@latest lint docs/api/modules/identity.yaml` and `.../admin.yaml`: valid, 0 errors, 0 warnings, no rule disabled.

## DECISION items

1. `x-authz: Anonymous` added for `Login`, `RefreshSession`, `Logout` (R4 lists only three values).
2. Logout is authenticated by the refresh cookie only and revokes all sessions of the user (domain gap).
3. Unknown email, wrong password and inactive user all give 401 `Identity.InvalidCredentials` on login.
4. `RefreshSession` and `Logout` require header `X-Requested-With: TaskPilot` as CSRF defence in depth.
5. Access token lifetime 900 s; field `expiresIn` is authoritative.
6. Password policy 12..128 characters enforced by the API; the domain has none.
7. Password change leaves refresh tokens valid (inherited from the domain DECISION).
8. Users and AI provider do not use ETag/If-Match (R8 is tasks only).
9. `ConfigureAiProvider` is an upsert (201 first time, 200 after); omitting `apiKey` keeps the stored key; a key cannot be cleared.
10. `TestAiProvider` tests the saved config, no body; provider failure is `200 {ok:false}`, not an HTTP error.
11. `ListUsers` is ordered by `createdAt`, `id` and filters by `role`, `isActive`.
12. Deactivate/reactivate are POST sub-resources `deactivation` / `reactivation` (R7 style), not PATCH of `isActive`.

## Requests for changes outside owned files

- Lead: `docs/api/openapi.yaml` wire the 14 paths and remove the `/auth/refresh` PLACEHOLDER; add the `refreshCookie` scheme to the
  root; index ADRs 0030-0034 in `docs/adr/README.md` (0032 Proposed).
- Lead: no SHARED-CANDIDATE components were needed, but a shared `Unauthenticated` response with `WWW-Authenticate` (defined locally
  in identity.yaml) would help WS2-4; admin.yaml uses shared `Unauthorized`.
- Domain (request, not edited): add `IdentityErrors` for `InvalidCredentials`, `UserNotFound`, and an `ErrorType.Unauthenticated`
  (or confirm the Api owns 401); add `AgentErrors.ProviderNotConfigured`; add single-token revocation to `User`; optional: revoke
  refresh tokens in `ChangePassword` (needs a clock parameter).
- Application: a password policy and the codes `Validation.Failed`, `Auth.*`, `Identity.PasswordPolicy`,
  `Identity.CurrentPasswordIncorrect`, `Common.Unexpected` are Api-layer codes to implement.
- Lead: ADR for R8 (CONFIRM) belongs to WS3's range; not written here.
