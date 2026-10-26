# Task 2.5 contract decisions (R1-R14) and shared rules

Source of truth for every workstream. Do not revisit R-ids. Items marked CONFIRM become ADRs with status Proposed.

## Decisions

R1  Style and naming. JSON over HTTPS, base path `/api/v1` (URL versioning; `/health` stays outside). Plural kebab-case resource
    nouns; camelCase JSON properties; ids are opaque strings in `format: uuid` matching the domain's strongly-typed ids; timestamps
    RFC 3339 UTC; enums as strings with exactly the C# member names (e.g. `ToDo`, `Doing`). operationId = PascalCase VerbNoun that
    will become the controller action name (e.g. `MoveTask`). Every operation has a tag = module and the extensions
    `x-moscow: must|should|could` and `x-domain-command: <Aggregate.Method>` (or `query`).
R2  Errors: RFC 9457 Problem Details (`application/problem+json`) for every 4xx/5xx, with extensions `code` (= DomainError.Code, e.g.
    `Tasks.InvalidTransition`), `traceId`, and `errors` (field -> messages) for validation. Status mapping from the domain error
    kind: validation 400, unauthenticated 401, forbidden 403, not found 404, state/rule conflict (invalid transition, blocked task,
    run already terminal) 409, concurrency mismatch 412, unsupported media 415, too many requests 429. WS1 writes the mapping table
    against the real DomainError / ErrorType code (`ErrorType` today: Failure, Validation, NotFound, Conflict, Forbidden); if the
    domain has no error kind to map from, record a DECISION and a request to the lead.
R3  Authentication: no self-registration (users are created by the administrator). Endpoints: `POST /auth/login`, `POST /auth/refresh`,
    `POST /auth/logout`, `GET /me`, `PUT /me/password`. Short-lived JWT access token returned in the body, sent as
    `Authorization: Bearer`. Refresh token in an httpOnly, Secure, SameSite=Strict cookie with Path=/api/v1/auth; rotated on every
    refresh; reuse of a revoked token revokes the family. CONFIRM (ADR Proposed): cookie transport for the refresh token instead of
    the body.
R4  Authorization: a global Administrator role (`Role.Admin`) plus access to projects through teams (N:M ProjectAccess). Each operation
    declares `x-authz: Authenticated | Administrator | ProjectAccess`. A project (or anything under it) the caller cannot access
    returns 404, not 403 (no enumeration); 403 is only for an authenticated user lacking a role on a resource it can see. Members
    and administrators can both configure a project's repository.
R5  Commands, not generic CRUD, for state changes. Task fields edit with `PATCH /tasks/{taskId}` (`application/merge-patch+json`, only
    editable fields). Status changes go through ONE board endpoint `POST /tasks/{taskId}/moves` `{ to: TaskStatus, position? }`,
    resolved by the TaskTransitions policy (409 + `Tasks.InvalidTransition` otherwise). Other commands are action sub-resources named
    after the domain command (block/unblock, reassignment, refinement answers, run cancellation...). No RPC verbs in paths.
R6  Reassignment: `PUT /tasks/{taskId}/assignee` with `{ assignee: Actor, workingBranch, instruction? }`; `instruction` required when
    the new assignee is the agent (422 is NOT used: 400 with `errors.instruction`). Human->agent returns 202 with `Location` of the
    queued AgentRun; human<->human or agent->human returns 200 with the task.
R7  Long-running agent work is asynchronous: any operation that queues an AgentRun returns `202 Accepted` + `Location:
    /api/v1/agent-runs/{runId}` + the run resource. Clients poll `GET /agent-runs/{runId}` (and get live updates via SignalR when
    the Should item exists; the hub is NOT part of this contract, only noted in conventions.md). `POST
    /agent-runs/{runId}/cancellation` cancels cooperatively (202). Escalation is visible on the run (`status`, `escalationKind`,
    `reason`) and on the task (blocked flag / back to Backlog).
R8  Optimistic concurrency on tasks: responses carry `ETag`; mutating task operations require `If-Match` (412 on mismatch, 428 if
    missing). CONFIRM (ADR Proposed). If the schema has no version/rowversion column, WS3 records a DECISION and a request to the
    lead (a migration is out of scope here).
R9  Collections: cursor pagination (`limit`, default 50, max 200; `cursor` opaque; response `{ items, nextCursor }`) for comments,
    activity, agent runs, users. The board is NOT paginated: `GET /projects/{projectId}/board` returns the five columns with their
    task cards (summary projection) in one call.
R10 Secrets are write-only: the AI provider API key and repository credentials are accepted on write and never returned; reads expose
    `hasApiKey` / `hasCredentials` booleans. AI provider config is the installation-wide singleton `GET|PUT /admin/ai-provider`
    (Administrator) plus `POST /admin/ai-provider/test` (connectivity check, returns provider/model and latency, never the key).
R11 Agent outputs exposed read-only and typed: the analyst's refinement round (questions, proposed score, isReady, rationale) and the
    pipeline proposal (plan, design notes, unified-diff patch, tests, reviewer findings) as schemas derived from the Domain output
    contracts (AnalystOutput, PlannerOutput, ...). Applying an approved patch (Could, #14) is `POST
    /agent-runs/{runId}/proposal/approval`, explicit human action, never automatic.
R12 Activity history: `GET /tasks/{taskId}/activity` returns ActivityEntry items including agent actions with token usage
    (input/output tokens, model) and cost when known.
R13 Files: attachments (Should) use `multipart/form-data` upload and a download endpoint with `Content-Disposition`; max size declared
    in the contract; 413 on overflow.
R14 Contract-first: docs/api/openapi.yaml is the source of truth until the controllers exist; later tasks must keep the runtime
    document (built-in ASP.NET Core OpenAPI) equivalent to it. Record this in an ADR; how equivalence is checked is a follow-up.

## Shared rules (every workstream)

- Contract = R1-R14 + `docs/api/components/common.yaml`. Reference shared components with
  `$ref: '../components/common.yaml#/components/<kind>/<Name>'`; never copy them. Available: schemas Id, Timestamp, ActorKind, Actor,
  TaskStatus, Problem, ValidationProblem, CursorPage; parameters Limit, Cursor, IfMatch; headers ETag, Location; responses BadRequest,
  Unauthorized, Forbidden, NotFound, Conflict, PreconditionFailed, PreconditionRequired, TooManyRequests. Need a new shared
  component: define it locally with a `# SHARED-CANDIDATE` comment and list it under "Requests for changes outside owned files".
- Anything the R-ids do not settle: a `# DECISION:` YAML comment next to it and a line in the report; never guess silently. Never
  expose something the domain cannot do; if the contract needs a domain change, list it as a request. Domain code is NOT edited.
- Files: edit only the files you own. Lead-only: openapi.yaml, components/common.yaml, README.md, coverage.md, dist/*, redocly.yaml,
  docs/adr/README.md, anything under src/ and web/.
- Module files are standalone OpenAPI 3.1 documents (stub already in place: info with license, servers `/api/v1`, bearerAuth, your
  tag). Keep that header. Path keys are relative to `/api/v1` (e.g. `/tasks/{taskId}`). Module-local schemas go under your file's
  `components.schemas`. The lead wires path items into the root at integration. DEVIATION from the original brief: lint your module
  directly, not through the root: `npx @redocly/cli@latest lint docs/api/modules/<file>.yaml` (0 errors, 0 warnings; never disable
  a rule to pass). Do not add redocly to any package.json.
- Per operation: summary, description naming the domain command and the business rule ids it enforces (docs/domain/domain-model.md,
  docs/domain/rule-coverage.md), parameters, request schema, success response(s) with example, every error response it can return with
  its `code`, `x-authz`, `x-moscow`, `x-domain-command`. Every 4xx/5xx uses `application/problem+json` with the shared Problem.
  Schemas: `additionalProperties: false`, `required` lists, `readOnly`/`writeOnly` where it applies, at least one example per
  request/response. Reference domain output contracts from src/TaskPilot.Domain (read the real C# types: enums, limits, errors).
- Diagrams in Mermaid `sequenceDiagram`; participants Web, Api, Domain, SQL Server, RabbitMQ, Worker, LLM as relevant; message names =
  exact operationIds, domain methods and event names.
- ADRs follow the template in docs/adr/README.md; number only within your range; status Proposed where marked CONFIRM, otherwise
  Accepted. Do NOT edit docs/adr/README.md (lead indexes them).
- Git: AGENTS.md rules (caveman-commit skill for every commit message, no agent attribution, no Co-Authored-By, configured identity),
  commit on your branch only, never push.
- Report (final message + `docs/orchestration/api-contracts/ws<N>-report.md`, committed): Summary - Files - Decisions implemented
  (map to R-ids) - Operations (operationId, method, path, x-moscow, x-domain-command) - Domain commands NOT exposed and why - Lint
  result - DECISION items - Requests for changes outside owned files.
