# API conventions

Binding for every module under `docs/api/modules/`. Source: `docs/orchestration/api-contracts/decisions.md` (R1-R14). The contract
is OpenAPI 3.1 in `docs/api/openapi.yaml` plus module files; shared pieces live in `docs/api/components/common.yaml`. Decisions are
recorded in ADRs 0030-0034.

## 1. Style, naming and versioning (R1, ADR 0030)

- JSON over HTTPS. Base path `/api/v1`; `/health` is outside it. A breaking change creates `/api/v2` next to `/api/v1`; additive
  changes (new optional fields, new endpoints, new enum members clients must tolerate) stay in v1. There is no header or media-type
  versioning.
- Resource nouns are plural kebab-case (`/agent-runs`, `/admin/ai-provider`). JSON properties are camelCase.
- Ids are opaque `string` with `format: uuid` (the value of the domain's strongly-typed ids). Clients never build or parse them.
- Timestamps are RFC 3339 UTC with `Z` (`2026-10-22T09:30:00Z`). Durations are integer seconds or milliseconds in the field name
  (`expiresIn`, `latencyMs`).
- Enums are strings with exactly the C# member names (`ToDo`, `Doing`, `Admin`); never numbers.
- `operationId` is PascalCase VerbNoun and becomes the controller action name (`MoveTask`). Every operation has `tags: [module]`,
  `x-moscow: must|should|could`, `x-domain-command: <Aggregate.Method>` (or `query`) and `x-authz`.
- Schemas set `additionalProperties: false`, list `required`, mark `readOnly` / `writeOnly`, and carry at least one example.

Example (excerpt of `ListUsers`):

```http
GET /api/v1/admin/users?limit=2&role=Member HTTP/1.1
Authorization: Bearer eyJhbGciOi...
```

## 2. Errors: Problem Details (R2, ADR 0031)

Every 4xx/5xx body is `application/problem+json` (RFC 9457) using the shared `Problem` schema, with the extensions `code`, `traceId`
and, for 400 validation, `errors` (`ValidationProblem`).

```http
HTTP/1.1 409 Conflict
Content-Type: application/problem+json

{ "type": "about:blank", "title": "The last active admin cannot be deactivated or demoted", "status": 409,
  "code": "Identity.LastAdmin", "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-00f067aa0ba902b7-01" }
```

```http
HTTP/1.1 400 Bad Request
Content-Type: application/problem+json

{ "type": "about:blank", "title": "Validation failed", "status": 400, "code": "Validation.Failed", "traceId": "00-4bf9...-01",
  "errors": { "instruction": ["An instruction is required when assigning to the agent."] } }
```

- `code` is the stable `DomainError.Code` (`Area.Name`). Clients branch on `code`, never on `title` or `detail`.
- `title` is a short human summary; `detail` may add context; neither is localized or stable.
- `errors` keys are camelCase JSON paths of the request body (or query parameter names); values are message arrays.
- `traceId` is the W3C trace id of the request, also logged server-side.
- 5xx never leaks exception text: `code` is `Common.Unexpected` and only `traceId` helps.

### 2.1 Mapping table (written against `ErrorType` and `DomainError` in `src/TaskPilot.Domain/Common/Results`)

`ErrorType` today has exactly five members: `Failure`, `Validation`, `NotFound`, `Conflict`, `Forbidden`. `DomainError(Code, Description,
Type)` carries the kind, so the Api maps by `Type` and publishes `Code`.

| `ErrorType` | HTTP | Meaning | Examples |
|---|---|---|---|
| `Validation` | 400 | Input or value-object rule violated | `Identity.EmailInvalid`, `Agents.ModelRequired`, `Common.ScoreInvalid` |
| `NotFound` | 404 | The referenced thing does not exist (or the caller may not know it exists, R4) | `Identity.TokenNotFound` (see 2.2), `Identity.MemberNotInTeam` |
| `Conflict` | 409 | State or rule conflict | `Identity.EmailTaken`, `Identity.LastAdmin`, `Agents.InvalidTransition` |
| `Forbidden` | 403 | Authenticated but not allowed | `Identity.CreatorNotAdmin`, `Agents.NotAdmin` (exceptions in 2.2) |
| `Failure` | 500 | Unexpected, not a modelled business outcome | `Common.NullValue` |

Statuses with no domain error kind (raised by the Api layer, with application-level `code`s):

| HTTP | Source | Code examples |
|---|---|---|
| 401 | Missing, expired or invalid access token; bad credentials; unusable refresh token | `Auth.Unauthenticated`, `Auth.AccessTokenExpired`, `Identity.InvalidCredentials` |
| 412 | `If-Match` does not match the current ETag (R8) | `Concurrency.PreconditionFailed` |
| 413 | Upload larger than the declared maximum (R13) | `Files.TooLarge` |
| 415 | Unsupported `Content-Type` | `Http.UnsupportedMediaType` |
| 428 | `If-Match` missing on a task mutation (R8) | `Concurrency.PreconditionRequired` |
| 429 | Rate limit | `Http.TooManyRequests` (with `Retry-After`) |

DECISION: the domain has no `Unauthenticated`, `Concurrency`, `UnsupportedMedia` or `RateLimited` kinds, so these are produced by
Api middleware, not mapped from `DomainError`. Request to the lead: add `ErrorType.Unauthenticated` (or confirm the Api owns 401).

### 2.2 Per-code exceptions to the kind mapping

| Code | Kind | HTTP | Reason |
|---|---|---|---|
| `Identity.TokenNotFound` | NotFound | 401 | On `RefreshSession` an unusable token is an authentication failure, not a missing resource |
| `Identity.TokenExpired`, `Identity.TokenRevoked` | Forbidden | 401 | Same: the credential is unusable; the client must log in again |
| `Identity.UserInactive` | Forbidden | 401 on `Login` / `RefreshSession` / bearer requests, 403 on `ChangeMyPassword` | Never reveal on login that the account exists but is inactive |
| any `NotFound` / `Forbidden` under a project the caller cannot access | - | 404 | R4, ADR 0033 (no enumeration) |

Codes introduced by the Api layer (not in the domain, listed in each workstream report as requests): `Validation.Failed`,
`Auth.*`, `Identity.InvalidCredentials`, `Identity.CurrentPasswordIncorrect`, `Identity.PasswordPolicy`, `Identity.UserNotFound`,
`Agents.ProviderNotConfigured`, `Common.Unexpected`.

## 3. Authentication and authorization (R3, R4, ADRs 0032, 0033)

- Access token: short-lived JWT (15 minutes) from `Login` / `RefreshSession`, sent as `Authorization: Bearer`. Expired: 401
  `Auth.AccessTokenExpired`; the client calls `RefreshSession` once and retries.
- Refresh token: httpOnly, Secure, SameSite=Strict cookie `tp_refresh`, `Path=/api/v1/auth`, never in a body; rotated on every
  refresh; reuse of a revoked token revokes the whole family. Details and diagrams in [`flows/auth.md`](flows/auth.md).
- No self-registration. Administrators create users.
- Every operation declares `x-authz: Anonymous | Authenticated | Administrator | ProjectAccess`. `Anonymous` is used only by
  `Login`, `RefreshSession` and `Logout`.
- 404 over 403 (R4): an unknown project, a project the caller has no team access to, and anything below it all return the same 404.
  403 is only for an authenticated user lacking a role on a resource it can see (for example a non-admin on `/admin/*`).

## 4. Commands, not generic CRUD (R5, R6)

State changes are named after the domain command, as sub-resources, never RPC verbs in paths:

```http
PUT  /api/v1/admin/users/{userId}/role            { "role": "Admin" }
POST /api/v1/admin/users/{userId}/deactivation
POST /api/v1/tasks/{taskId}/moves                 { "to": "Doing" }
```

A command that creates nothing returns `200` with the changed resource (or `204` when there is nothing useful to return); a command
that creates returns `201` with `Location`.

## 5. Asynchronous operations: 202 pattern (R7)

Anything that queues an `AgentRun` returns `202 Accepted`, `Location: /api/v1/agent-runs/{runId}` and the run resource. Clients poll
`GET /agent-runs/{runId}`; `cancellation` is cooperative and also 202.

```http
HTTP/1.1 202 Accepted
Location: /api/v1/agent-runs/9b0f6c2e-...
```

## 6. Optimistic concurrency: ETag / If-Match (R8, tasks)

Task responses carry `ETag` (derived from the aggregate rowversion). Mutating task operations require `If-Match`; mismatch gives 412
`Concurrency.PreconditionFailed`, absence gives 428. Other resources (users, AI provider) do not use ETags: DECISION, R8 limits it
to tasks even though every aggregate root has a `Version` column (`docs/db/schema.md`).

## 7. Pagination (R9)

Collections of comments, activity, agent runs and users are cursor paginated: query `limit` (1-200, default 50) and `cursor` (opaque),
response `{ "items": [...], "nextCursor": "..." | null }` via the shared `CursorPage`. A cursor is bound to the same filters and order;
a malformed cursor is 400. The board is not paginated (R9).

```http
GET /api/v1/admin/users?limit=50&cursor=eyJjIjoi...
HTTP/1.1 200 OK
{ "items": [ ... ], "nextCursor": null }
```

## 8. Secrets are write-only (R10)

API keys and repository credentials are accepted in request bodies (`writeOnly: true`) and never returned or logged; reads expose
`hasApiKey` / `hasCredentials`. Passwords follow the same rule; no response contains a password hash or a refresh token value.
Omitting a secret on update keeps the stored one; there is no way to read it back.

## 9. Files (R13)

Uploads are `multipart/form-data`, downloads use `Content-Disposition`, the maximum size is declared in the contract, overflow is 413.

## 10. SignalR note

Live updates (a Should item) use a SignalR hub. The hub is not part of this contract; the REST polling endpoints above are always
sufficient and authoritative.

## 11. Contract-first (R14, ADR 0034)

`docs/api/openapi.yaml` is the source of truth until the controllers exist. The runtime document from the built-in ASP.NET Core
OpenAPI support must stay equivalent to it; how equivalence is checked is a follow-up task. Each module is linted standalone with
`npx @redocly/cli@latest lint docs/api/modules/<file>.yaml` (0 errors, 0 warnings).
