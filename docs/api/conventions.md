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
- `x-domain-command` may list alternatives separated by ` | ` when the API picks the command from the state (`AssignTask`:
  `TaskItem.Assign | TaskItem.Reassign`; `ConfigureAiProvider`: `AiProviderConfig.Configure | AiProviderConfig.Update`). A command
  that does not exist in the domain yet is marked `(requested)`. `MoveTask` names the
  policy `TaskTransitions.ForDrag`; its description lists the seven commands it can run.
- Schemas set `additionalProperties: false`, list `required`, mark `readOnly` / `writeOnly`, and carry at least one example.
- Actors are `Actor { kind, userId? }` and carry ids only. A non-administrator resolves an id to a display name with
  `GET /projects/{projectId}/members` (`ListProjectMembers`, `{ id, displayName, isActive }`, no email), which is also the
  candidate list for the `AssignTask` picker; `ListUsers` and `GetUser` are administrator-only (ADR 0037 addendum).
- Run resources expose `reason` (R7) for the failure or escalation text. Analyst `rationale` (R11) is not delivered until the domain
  persists it (ADR 0045).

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
- 5xx never leaks exception text: `code` is `Common.Unexpected` and only `traceId` helps. This holds for every 5xx, including an
  `ErrorType.Failure` returned by the domain (for example `Common.NullValue`): the domain code is logged with the `traceId`, never
  published.

### 2.1 Mapping table (written against `ErrorType` and `DomainError` in `src/TaskPilot.Domain.Contracts/Common/Results`)

`ErrorType` today has exactly five members: `Failure`, `Validation`, `NotFound`, `Conflict`, `Forbidden`. `DomainError(Code, Description,
Type)` carries the kind, so the Api maps by `Type` and publishes `Code`.

| `ErrorType` | HTTP | Meaning | Examples |
|---|---|---|---|
| `Validation` | 400 | Input or value-object rule violated | `Identity.EmailInvalid`, `Agents.ModelRequired`, `Common.ScoreInvalid` |
| `NotFound` | 404 | The referenced thing does not exist (or the caller may not know it exists, R4) | `Identity.TokenNotFound` (see 2.2), `Identity.MemberNotInTeam` |
| `Conflict` | 409 | State or rule conflict | `Identity.EmailTaken`, `Identity.LastAdmin`, `Agents.InvalidTransition` |
| `Forbidden` | 403 | Authenticated but not allowed | `Identity.CreatorNotAdmin`, `Agents.NotAdmin` (exceptions in 2.2) |
| `Failure` | 500 | Unexpected, not a modelled business outcome | `Common.NullValue` is logged; the response code is `Common.Unexpected` |

The `Forbidden` kind is reached through the API only for rules the authorization gate cannot see (`Tasks.NotCommentAuthor`,
`Tasks.AgentCommentImmutable`). `Identity.CreatorNotAdmin`, `Agents.NotAdmin` and `Projects.NotAdmin` are unreachable: the
`x-authz: Administrator` gate rejects a non-administrator first with `Auth.AdminRequired`.

Statuses with no domain error kind (raised by the Api layer, with application-level `code`s) are listed in 2.3.

DECISION: the domain has no `Unauthenticated`, `UnsupportedMedia` or `RateLimited` kinds, so these are produced by
Api middleware, not mapped from `DomainError`. Concurrency is the exception since task 3.1: `ErrorType.PreconditionFailed` (412) and
`ErrorType.PreconditionRequired` (428) exist so the domain port can report a stale version as a value. Request to the lead: add `ErrorType.Unauthenticated` (or confirm the Api owns 401).

### 2.2 Per-code exceptions to the kind mapping

| Code | Kind | HTTP | Reason |
|---|---|---|---|
| `Identity.TokenNotFound` | NotFound | 401 | On `RefreshSession` an unusable token is an authentication failure, not a missing resource |
| `Identity.TokenExpired`, `Identity.TokenRevoked` | Forbidden | 401 | Same: the credential is unusable; the client must log in again |
| `Identity.UserInactive` | Forbidden | 401, always, and only for the caller: on `RefreshSession` and on bearer requests (login answers `Identity.InvalidCredentials`) | Never reveal on login that the account exists but is inactive. An inactive caller never reaches `ChangeMyPassword` |
| any `NotFound` / `Forbidden` under a project the caller cannot access | - | 404 | R4, ADR 0033 (no enumeration) |

### 2.3 Registry of every non-domain code

Codes produced by the Api layer (middleware, authorization gate or application pre-checks), plus the domain codes whose HTTP mapping
or meaning needs a note (Owner `Domain (...)`); the remaining `DomainError` codes follow section 2.2 by kind. Clients branch on `code`,
and each condition has exactly one code.

| Code | HTTP | Owner | Meaning |
|---|---|---|---|
| `Validation.Failed` | 400 | Api validation | Malformed body or query, with `errors` (framework binding and validation failures included, one shape); also an inactive user in `AddTeamMember` (`errors.userId`), a missing `X-Requested-With`, a malformed `If-Match` (`errors["If-Match"]`) and an invalid `position` (`errors.position`: NaN, Infinity or outside the decimal range) |
| `Identity.CurrentPasswordIncorrect` | 400 | Identity application | Wrong current password (`errors.currentPassword`) |
| `Identity.PasswordPolicy` | 400 | Identity application | New password outside 12..128 characters (`errors.newPassword`) |
| `Auth.Unauthenticated` | 401 | Authentication middleware | Missing or malformed access token |
| `Auth.AccessTokenExpired` | 401 | Authentication middleware | Expired access token; call `RefreshSession` once |
| `Auth.RefreshTokenMissing` | 401 | Identity application | No `tp_refresh` cookie on `RefreshSession` |
| `Identity.InvalidCredentials` | 401 | Identity application | Unknown email, wrong password or inactive account on `Login` |
| `Auth.AdminRequired` | 403 | Authorization gate | Every `x-authz: Administrator` rejection; the single shared `AdminRequired` response |
| `Projects.CursorInvalid` | 400 | Projects application | Malformed `cursor` on `ListProjectMembers` (`errors.cursor`) |
| `Common.NotFound` | 404 | Application | Missing or invisible resource that has no own not-found code, today a team (R4). Resources with their own code answer it instead, with the same 404 for missing and inaccessible: `Projects.NotFound` (project, board), `Tasks.NotFound` (task and below), `Identity.UserNotFound` (user, ADR 0033) |
| `Identity.UserNotFound` | 404 | Application | Unknown user id (`GetUser`, admin operations, `AddTeamMember` body) |
| `Agents.ProviderNotConfigured` | 404 on `GetAiProvider` / `TestAiProvider`, 409 on `QueueAnalystRun` and the re-evaluation of `AnswerRefinementQuestion` | Domain (kind NotFound; the 409 uses the Conflict copy `AgentErrors.ProviderNotConfiguredConflict`, same code and text, task 3.6 C12) | The AI provider singleton was never configured (task 3.5a; `AgentErrors.ProviderNotConfigured`) |
| `Llm.InvalidOutput`, `Llm.ProviderUnavailable`, `Llm.RateLimited`, `Llm.ModelNotAvailable`, `Llm.ContextTooLarge`, `Llm.ProviderNotSupportedYet`, `Llm.InvalidRequest`, `Llm.AuthenticationFailed`, `Llm.ProviderNotInstalled`, `Llm.BudgetExceeded` | none | Domain (`LlmErrors`) | Never a response code: they are internal to the provider layer. `TestAiProvider` turns them into `200` with `ok: false` and one fixed `message` (see `AiProviderTestResult`); the agent stages (3.6) record them on the run |
| `Tasks.ActivityModelInvalid`, `Tasks.ActivityCostInvalid` | none | Domain (kind Validation) | Writing an activity entry with a model of 0 or over 200 characters, or a negative cost; internal, no endpoint writes activity (R12) |
| `Agents.EndpointNotAllowed` | 400 | Domain (kind Validation) | `ConfigureAiProvider`: a `ClaudeCodeCli` configuration with an endpoint (`errors.endpoint`) |
| `Agents.CredentialKindRequired` | 400 | Domain (kind Validation) | `ConfigureAiProvider`: `ClaudeCodeCli` without `credentialKind` (`errors.credentialKind`) |
| `Agents.MaxUsdInvalid` | 400 | Domain (kind Validation) | `ConfigureAiProvider`: `maxUsdPerCall` not greater than zero (`errors.maxUsdPerCall`) |
| `Agents.ProposalNotFound` | 404 | Domain (kind NotFound, tasks 3.7/3.8) | `GetAgentRunProposal`, `DownloadAgentRunProposalPatch`: the run has no proposal (it did not succeed, or it is an Analyst run) |
| `Tasks.AgentHandoverNotAllowed` | 409 | Domain (kind Conflict, tasks 3.7/3.8) | `AssignTask` to the agent: the task is not in ToDo or Doing (4th pre-check of C13, after `Projects.Archived`, `Agents.ProviderNotConfigured`, `Projects.RepositoryNotSynced`; before `Tasks.Blocked`, `Agents.RunAlreadyActive`) |
| `Tasks.AgentRunActive` | 409 | Domain (kind Conflict, tasks 3.7/3.8) | `AssignTask` from the agent to a human, and `MoveTask` (after `Projects.Archived`, before the domain rules), while the task has a Queued or Running run of any kind ("Cancel the agent run first"); checked after the 400s |
| `Agents.RunNotRetryable` | 409 | Domain (kind Conflict, ADR 0138) | `RetryAgentRun`: not a Pipeline run, not Failed, Escalated or Cancelled, or not the latest run of the task |
| `Tasks.AgentNotAssigned` | 409 | Domain (kind Conflict, ADR 0138) | `RetryAgentRun`: the task is no longer assigned to the agent |
| `Tasks.SummaryBodyTooLong` | 400 | Domain (kind Validation, tasks 3.7/3.8) | `TaskItem.AddSummary`: the body has more than 4000 characters. Over HTTP the request validation answers first with `Validation.Failed` (`errors.body`) |
| `Tasks.SummaryOutcomeRequired` | 400 | Domain (kind Validation, tasks 3.7/3.8) | `TaskItem.AddSummary` without an outcome. Over HTTP a missing `outcome` fails JSON binding first: `Validation.Failed`, `errors.body` naming `outcome` |
| `Agents.StageCannotAskForContext`, `Agents.BaseAlreadyRecorded` | none | Domain (kinds Validation, Conflict; tasks 3.7/3.8) | A Reviewer (or Architect / Tester) stage recorded with outcome MissingContext; a second, different base commit or branch recorded on a pipeline run. Internal to the Worker's pipeline handler, no endpoint |
| `Agents.WorkingBranchIsDefault` | 400 | Domain (kind Validation, ADR 0164) | `AssignTask` to the agent, `RetryAgentRun`: the link allows agents to push and the working branch is its default branch (`errors.workingBranch` on `AssignTask`) |
| `Agents.DeliveryInProgress` | 409 | Domain (kind Conflict, ADR 0164) | `AssignTask` to the agent, `RetryAgentRun` (after `Projects.RepositoryNotSynced`, only while the link allows agents to push): the last delivery of the task is not finished |
| `Agents.DeliveredCommitNotSynced` | 409 | Domain (kind Conflict, ADR 0164) | Same operations, after `Agents.DeliveryInProgress`: the last agent commit on this branch is newer than the last successful sync |
| `Agents.DeliveryNotRetryable` | 409 | Domain (kind Conflict, ADR 0164) | `RetryAgentRunDelivery`: the run has no delivery, or it is in progress, Delivered or in Conflict |
| `Agents.PushNotEnabled` | 409 | Domain (kind Conflict, ADR 0164) | `RetryAgentRunDelivery`: the link of the delivery does not allow agents to push, or is no longer the project's link |
| `Agents.DeliveryInvalid`, `Agents.DeliveryInvalidTransition`, `Agents.DeliveryCommitRequired`, `Agents.DeliveryFailureInvalid`, `Agents.DeliveryPullRequestRequired`, `Agents.PullRequestReferenceInvalid`, `Agents.CommitSubjectInvalid` | none | Domain (ADR 0164) | Guards of the delivery aggregate; internal to the Worker |
| `AgentDelivery.<code>` | none | Domain (`AgentDeliveryFailures`) | Never a response code: the delivery ports return it and the run shows the code as `delivery.failureCode` |
| `Agents.RunAlreadyActive` | 409 | Domain (kind Conflict, task 3.6) | `AssignTask` to the agent (last 409 pre-check, tasks 3.7/3.8), `QueueAnalystRun` (and the re-evaluation): a Queued or Running run exists for the task, a pending cancellation request included; also the answer when the filtered unique index on the active run wins a race (the `Concurrency.PreconditionFailed` of that save is mapped to this code, C13) |
| `Agents.RunNotActive` | 409 | Domain (kind Conflict, task 3.6) | `CancelAgentRun` on a run that already finished (Succeeded, Failed, Escalated or Cancelled); replaces `Agents.InvalidTransition` there (C5) |
| `Refinement.QuestionsUnanswered` | 409 | Domain (kind Conflict) | `QueueAnalystRun`: the Open round still has unanswered questions (task 3.6, C11) |
| `Refinement.MaxRoundsReached` | 409 | Domain (kind Conflict) | `QueueAnalystRun`: the task has `Agents__Analyst__MaxManualRounds` rounds in total, or (mode normal) no Open round and the current automatic chain has `Agents__Analyst__MaxRounds` rounds (ADR 0138) |
| `Refinement.AlreadyPromoted` | 409 | Domain (kind Conflict, task 3.6; checked by the application) | `ConfirmRefinementScore` after the task left Backlog |
| `Refinement.RationaleRequired` | none | Domain (kind Validation, task 3.6) | A round opened or evaluated without a rationale of 1-2000 characters; internal to the analyst run (an invalid model output is retried, never answered) |
| `Concurrency.PreconditionFailed` | 412 | Domain (`ErrorType.PreconditionFailed`) | `If-Match` does not match the current version, checked before any domain rule and again atomically by the conditional UPDATE (R8, ADR 0070) |
| `Concurrency.PreconditionRequired` | 428 | Domain (`ErrorType.PreconditionRequired`) | `If-Match` missing on an operation that requires it (R8) |
| `Concurrency.Conflict` | 409 | Domain (kind Conflict) | An append-only write (`CreateTask`, `AddComment`, `UploadAttachment`, `AddLink`) or `ConfigureAiProvider` (two administrators saving at the same instant) still lost the race after 3 attempts; retry later (ADR 0070). An upload that loses stores nothing |
| `Tasks.ScoreRequired` | 400 | Domain (kind Validation) | `MoveTask` Backlog to ToDo without `score` on a task that has none (ADR 0069, ADR 0135) |
| `Tasks.ScoreNotAllowed` | 400 | Domain (kind Validation) | `MoveTask` with `score` on any move other than Backlog to ToDo |
| `Tasks.ManualPromotionRequiresHuman` | 403 | Domain (kind Forbidden) | Manual Backlog to ToDo by an agent actor; unreachable through the API (actor is always the caller) |
| `Tasks.CommentBodyTooLong` | 400 | Domain (kind Validation) | Comment body over 10000 characters after trimming (`AddComment`, `EditComment`) |
| `Tasks.TitleTooLong` | 400 | Domain (kind Validation) | Title over 200 characters after trimming (`CreateTask`, `UpdateTask`) |
| `Tasks.DescriptionTooLong` | 400 | Domain (kind Validation) | Description over 20000 characters after trimming |
| `Tasks.AssigneeNotAccessible` | 400 | Domain (kind Validation) | `AssignTask`: unknown, inactive or project-less user, one answer for all three (`errors.assignee`) |
| `Tasks.AttachmentTooLarge` | 413 | Api middleware | Upload larger than 10 MiB (R13); a domain code (kind Validation) mapped to 413. Every way of crossing the limit answers it: declared length, chunked body crossing it mid-read, the domain check |
| `Tasks.AttachmentInvalid` | 400 | Domain (kind Validation) | `UploadAttachment`: no `file` part, an empty file or a name that is empty after sanitising (`errors.file`) |
| `Tasks.AttachmentNotFound` | 404 | Domain (kind NotFound) | `DownloadAttachment`, `RemoveAttachment`: the attachment id is not on this task |
| `Tasks.AttachmentContentMissing` | 404 | Domain (kind NotFound) | `DownloadAttachment`: the attachment row exists but its stored file is missing (logged as a warning) |
| `Tasks.LinkTargetInvalid` | 400 | Domain (kind Validation) | `AddLink`: the target does not exist, is not visible to the caller or belongs to another project; one answer for all three (no enumeration) |
| `Tasks.SelfLink` | 400 | Domain (kind Validation) | `AddLink` to the task itself |
| `Tasks.DuplicateLink` | 409 | Domain (kind Conflict) | `AddLink`: the same target with the same `linkType` already exists |
| `Tasks.LinkNotFound` | 404 | Domain (kind NotFound) | `RemoveLink`: the link id is not on this task |
| `Projects.RepositoryNotLinked` | 404 | Domain (kind NotFound) | `GetProjectRepository`, `UpdateProjectRepository`, `UnlinkProjectRepository`, `SyncProjectRepository`, `ListProjectRepositoryBranches`: the project has no linked repository |
| `Projects.RepositoryAlreadyLinked` | 409 | Domain (kind Conflict) | `LinkProjectRepository`: the project already has a linked repository (one per project) |
| `Projects.RepositoryUrlInvalid` | 400 | Domain (kind Validation) | `LinkProjectRepository` / `UpdateProjectRepository`: not an absolute URL, or one with user information, a query or a fragment (`errors.url`) |
| `Projects.RepositoryUrlSchemeNotAllowed` | 400 | Domain (kind Validation) | Same operations: any scheme but `https`, including scp-like `git@host:path` (`errors.url`) |
| `Projects.RepositoryHostNotAllowed` | 400 | Domain (kind Validation), raised by `IRepositoryUrlPolicy` | Same operations: the host is not in `Git__AllowedHosts` (`errors.url`) |
| `Projects.AgentPushNeedsCredential` | 400 | Domain (kind Validation, ADR 0164) | `LinkProjectRepository` / `UpdateProjectRepository`: `allowAgentPush` true without a stored token (`errors.allowAgentPush`) |
| `Projects.RepositoryNotSynced` | 409 | Domain (kind Conflict) | `ListProjectRepositoryBranches` before a sync of the linked URL has succeeded; also returned internally by the repository context provider |
| `Projects.BranchNotFound` | none | Domain (kind NotFound) | Never a response code today: the repository context provider returns it for a branch the clone does not have (agent stages, 3.6 / 3.7) |
| `Projects.CommitShaInvalid` | none | Domain (kind Validation) | Internal: a commit id reported by the Worker is not 40 hexadecimal characters |
| `RepositorySync.<reason>` | none | Domain (`RepositorySyncFailures`) | Never a response code: the clone store returns it and the Worker records its fixed message as `lastSyncError` |
| `Http.UnsupportedMediaType` | 415 | Api middleware | Unsupported `Content-Type` |
| `Http.TooManyRequests` | 429 | Rate limiter | With `Retry-After`; any operation can return it |
| `Common.Unexpected` | 500 | Exception handler | Any unhandled exception or `ErrorType.Failure`; only `traceId` helps |

## 3. Authentication and authorization (R3, R4, ADRs 0032, 0033)

- Access token: short-lived JWT (15 minutes) from `Login` / `RefreshSession`, sent as `Authorization: Bearer`. Expired: 401
  `Auth.AccessTokenExpired`; the client calls `RefreshSession` once and retries.
- Refresh token: httpOnly, Secure, SameSite=Strict cookie `tp_refresh`, `Path=/api/v1/auth`, never in a body; rotated on every
  refresh; reuse of a revoked token revokes the whole family. Details and diagrams in [`flows/auth.md`](flows/auth.md).
- Mutating requests that rely on the cookie (`RefreshSession`, `Logout`) must send the marker header `X-Requested-With: TaskPilot`
  (anti-CSRF on top of SameSite=Strict and `Path=/api/v1/auth`); a missing or different value is 400 `Validation.Failed`.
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

`SyncProjectRepository` also answers `202`, but it queues no `AgentRun`: `Location` is the repository link
(`/api/v1/projects/{projectId}/repository`), the body is the link, and clients poll `GetProjectRepository` until `syncStatus` is
`Succeeded` or `Failed` (ADR 0104).

## 6. Optimistic concurrency: ETag / If-Match (R8, tasks)

Task responses carry `ETag` (derived from the aggregate's `xmin` version, `"<version>"`); every board card carries the same `version`. Task
operations that change the task's own fields (`UpdateTask`, `MoveTask`, `PromoteTask`, `BlockTask`, `UnblockTask`, `AssignTask`)
and the destructive child edits `EditComment`, `RemoveLink` and `RemoveAttachment` require `If-Match`; mismatch gives 412
`Concurrency.PreconditionFailed`, absence gives 428. `If-Match` is exactly one strong entity tag with the version, `"<version>"`,
the same text `ETag` carries; a weak tag (`W/`), a list, `*` or anything that is not a decimal `long` in quotes is 400
`Validation.Failed` with `errors["If-Match"]`. The version is compared before any domain rule (a stale client must reload, not get a
misleading 409) and handed to persistence as the original value of the concurrency token, so a write that races another one is
also a 412 (ADR 0070). `CreateTask` and `AddComment` take no `If-Match`: on a lost race they retry up to 3 times, then answer 409
`Concurrency.Conflict`.

Operations that mutate the `TaskItem` aggregate WITHOUT `If-Match`, and why: `AddComment`, `AddLink`, `UploadAttachment`,
`AddTaskCheckpoint`, `AddTaskSummary` and `AnswerRefinementQuestion` are append-only, so a new entry cannot overwrite another and a
new comment must not reject a concurrent move. They still bump the version, which makes a previously read ETag stale (ADR 0039).
`CancelAgentRun`, refinement score confirmation and the other agents operations act on their own aggregates and use no ETag. Other resources (users, AI provider) do not use ETags: DECISION, R8 limits it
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
There is no way to read a secret back. Omitting a secret on update behaves differently per resource, and clients must not assume
one rule:

- AI provider API key (`ConfigureAiProvider`): omitted keeps the stored key; required on the first Commercial or ClaudeCodeCli configuration (an API key or an OAuth token, per `credentialKind`), and for ClaudeCodeCli again after a change of kind or of `credentialKind` (ADR 0150).
- Repository credentials (`UpdateProjectRepository`, ADR 0103, which supersedes ADR 0036): omitting `credentials` keeps the stored
  token, except when the URL's host or port changes, which drops it (review 1 R1-03); an explicit `null`, an empty or a blank
  string removes it; any other string replaces it; any other JSON kind is 400. `UnlinkProjectRepository` discards it.

## 9. Files (R13)

Uploads are `multipart/form-data`, downloads use `Content-Disposition`, the maximum size is declared in the contract, overflow is 413.

## 10. SignalR note

Live updates (a Should item) use a SignalR hub. The hub is not part of this contract; the REST polling endpoints above are always
sufficient and authoritative.

## 11. Contract-first (R14, ADR 0034)

`docs/api/openapi.yaml` is the source of truth until the controllers exist. The runtime document from the built-in ASP.NET Core
OpenAPI support must stay equivalent to it; how equivalence is checked is a follow-up task. Each module is linted standalone with
`npx @redocly/cli@latest lint docs/api/modules/<file>.yaml` (0 errors, 0 warnings).
