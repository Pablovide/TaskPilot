# WS1: Conventions + identity + admin

Read first: `AGENTS.md`, `docs/orchestration/api-contracts/decisions.md` (R1-R14 and shared rules, binding),
`docs/api/components/common.yaml`, `docs/architecture/README.md` and what it indexes, `docs/adr/README.md`,
`docs/domain/domain-model.md`, `docs/domain/rule-coverage.md`, `docs/db/schema.md`, and the C# domain in `src/TaskPilot.Domain`.
Design task: no controllers, DTOs or C# changes.

## Owns
- docs/api/conventions.md (R1-R14 expanded with examples; error-code to status mapping table written against the real ErrorType / DomainError; pagination; ETag/If-Match; async 202 pattern; note on SignalR; secrets write-only; versioning)
- docs/api/modules/identity.yaml, docs/api/modules/admin.yaml

## Flows
- docs/api/flows/auth.md: login, refresh rotation (incl. reuse of a revoked token revoking the family), logout, expired access token

## ADR range
0030-0034. Minimum: REST style + URL versioning (R1); Problem Details + code mapping (R2); refresh token transport (R3, Proposed); 404-over-403 (R4); contract-first OpenAPI (R14).

## Scope
identity: login, refresh, logout, GET /me, PUT /me/password (mind the User and RefreshToken aggregates). admin: user management (create/list/update/deactivate users as the User aggregate allows; users list is cursor-paginated), global role, AI provider singleton (GET|PUT /admin/ai-provider, POST /admin/ai-provider/test) per R10 and ADR 0008. Also write the conventions that all other workstreams cite.

## Acceptance
- `npx @redocly/cli@latest lint` on each owned module file: 0 errors, 0 warnings.
- Every public domain command in your area is either an operationId or listed under "Domain commands NOT exposed and why".
- Report committed at `docs/orchestration/api-contracts/ws1-report.md`; commit all owned files on your branch.
