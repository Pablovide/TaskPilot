# Review 1: task 2.5 REST contract (branch `feat/api-contracts`)

Read-only cross-review. Scope: `docs/api/openapi.yaml`, `docs/api/modules/*.yaml`, `docs/api/components/common.yaml`,
`docs/api/conventions.md`, `docs/api/flows/*.md`, `docs/api/coverage.md`, ADRs 0030-0045, and the bundle `docs/api/dist/openapi.bundled.yaml`
(used to count operations). Checked against `src/TaskPilot.Domain`, `docs/domain/*`, `docs/architecture/*` and
`docs/orchestration/api-contracts/decisions.md` (R1-R14).

Method: operations, extensions and response sets were extracted from the bundle with a script and compared with the module files and
`coverage.md`; every `Area.Name` code in the contract was diffed against the string literals in the `*Errors.cs` files; every
`x-domain-command` was matched against the public methods of the aggregates; the flows were read line by line against the same sources.

Totals: **35 findings** = 5 high, 15 medium, 15 low. File:line cites are to the working tree at `e19eb76`.

## What was verified and is fine

- Bundle and modules agree: 63 operations, same paths, methods, tags, response codes, `x-moscow`, `x-domain-command`, `x-authz`.
- `coverage.md` matches the bundle row by row (63 rows) and the per-module MoSCoW totals (39 / 20 / 4) are correct.
- Every operation has `x-moscow`, `x-domain-command`, `x-authz`, exactly one tag, a summary and a description.
- Enums (`TaskStatus`, `Role`, `ProviderKind`, `AgentRunKind/Status`, `EscalationKind`, `PipelineStage`, `StageOutcome`, `LinkType`,
  `CheckpointKind`, `SummaryOutcome`, `ActivityType`, `RefinementOutcome`, `ReviewFindingKinds`) equal the C# members. `Score` values,
  `RunLimits` defaults, `ProjectKey` pattern, name/branch/email/title/block-reason limits equal the domain/EF limits.
- Every domain `DomainError.Code` cited exists with the quoted kind. Codes that do not exist in the domain are all declared as API-layer
  codes or as requests (see finding 20 for the registry gap).
- R2, R3, R4, R5, R9, R10, R13, R14 are applied. 404-over-403 (R4) is applied on all `ProjectAccess` operations.

---

## High

### 1. Non-administrators cannot resolve any user id to a name
- Severity: high
- Where: `docs/api/modules/admin.yaml:91-97` (`ListUsers`, `x-authz: Administrator`), `admin.yaml:141-145` (`GetUser`, Administrator),
  `docs/api/modules/projects.yaml:597` (team members are `{ userId, joinedAt }` only), `docs/api/modules/tasks.yaml:1089-1090`, `1229-1230`
  (`reporter`, `assignee`, comment `author` are `Actor { kind, userId }`).
- Evidence: the only user directory is administrator-only. `GetMe` returns only the caller. `GetTeam`/`ListTeams` return member ids without names.
  So a Member sees the board, comments and activity as a list of UUIDs, and the assignee picker of `AssignTask` (human assignee needs a
  `userId`, `tasks.yaml:430`) has no source of candidate users.
- Fix: add a read-only, project-scoped, non-admin lookup, e.g. `GET /projects/{projectId}/members` (`x-authz: ProjectAccess`, users reachable
  through the granted teams, `{ id, displayName, isActive }` only, no email), and/or embed a `displayName` in `Actor` responses. Mark Must,
  since `AssignTask` and the board are Must.

### 2. Refresh cookie name differs between the root document and everything else
- Severity: high
- Where: `docs/api/openapi.yaml:134-138` (`name: refreshToken`) vs `docs/api/modules/identity.yaml:259` (`name: tp_refresh`),
  `docs/api/conventions.md:99`, `docs/api/flows/auth.md:25`, ADR 0032.
- Evidence: the bundle (`dist/openapi.bundled.yaml`, `components.securitySchemes.refreshCookie.name`) resolved to `refreshToken`, so the
  published artifact and the generated clients disagree with ADR 0032, the Set-Cookie examples and the flow diagrams.
- Fix: set `name: tp_refresh` in `openapi.yaml`, rebuild the bundle. Remove the duplicate scheme definition from one of the two places.

### 3. `ConfirmRefinementScore` and `PromoteTask` cannot be used the way the contract describes
- Severity: high
- Where: `docs/api/flows/refinement.md:148-151` and `157-159`, `docs/api/modules/agents.yaml:157-171`, `docs/api/modules/tasks.yaml:265-276`;
  contradicted by `docs/architecture/state-machines/refinement-round.md` (Analyst sequence, gaps R3 and R5) and `task-status.md` D5 row 3.
- Evidence: the in-process handler `EvaluateRefinementOnAnalystSucceeded` runs `Evaluate`, `ToReadyRefinement` and `PromoteToToDo` in one unit of
  work. R5 of the state-machine doc: "handlers do both in one unit, so the promoted score is the one current at `ToReadyRefinement()`". The
  flow says "While the round is Ready and before promotion, a human may override the score", but that window only exists when promotion failed
  (`Tasks.Blocked`, task no longer in Backlog). In the normal case `ConfirmScore` after promotion silently changes a round whose score the task
  no longer uses, and the contract answers `Refinement.NotReady` (409), which is the wrong reason (round is Ready).
- Fix: decide the actual interaction. Either (a) the handler must not auto-promote and the human confirms/promotes (then fix the architecture
  doc and the `Actor.Agent` promote in `refinement.md:150`), or (b) auto-promotion stays and `ConfirmRefinementScore` is limited/removed, with a
  dedicated conflict code (`Refinement.AlreadyPromoted`, already requested as DECISION at `agents.yaml:170-171`). Document in `PromoteTask` that
  it is the manual retry path after `Tasks.Blocked`.

### 4. `MoveTask` into Done with a `position` always fails
- Severity: high
- Where: `docs/api/modules/tasks.yaml:218-219`, `docs/api/flows/board-move.md:162-169`, domain `TaskItem.cs:110-114` (`Move` returns
  `TaskClosed` when `Status == Done`) and `TaskItem.cs:187-196` (`Complete` sets Done).
- Evidence: the contract applies `TaskItem.Move(position)` "in the same unit of work" after the status command (the flow shows
  `SendToReview` then `Move`). For `Review -> Done`, `Complete` runs first, then `Move` fails with `Tasks.TaskClosed` (409). The request example
  and every drag-and-drop client send `position`. The failure is deterministic and the contract documents `TaskClosed` only as a Done-source error.
- Fix: specify the order (apply `Move` before the status command, or skip `Move` when the target is Done) and add a flow/test note. Optionally
  state that `position` is ignored for `to: Done`.

### 5. A failed, cancelled or escalated agent cannot be re-triggered through the contract
- Severity: high
- Where: `docs/api/modules/tasks.yaml:412-436` (`AssignTask`), domain `TaskItem.cs:262-265` (`to == Assignee` returns `Tasks.SameAssignee`),
  `docs/architecture/state-machines/task-status.md` gap G3 ("no auto-resume; a human reassigns").
- Evidence: the pipeline run starts only from a human-to-agent `Reassign` (D5 row 7). After a run ends Failed/Cancelled/Escalated the task
  assignee stays the agent, so `PUT /tasks/{taskId}/assignee {assignee: Agent}` returns 409 `Tasks.SameAssignee`. The only way to retry is
  two calls (assign to a human, then back to the agent), each needing a `contextNote`, and each recording a `Reassignment`. There is no
  pipeline-run endpoint (`QueueAnalystRun` is Analyst-only).
- Fix: either add `POST /tasks/{taskId}/agent-runs` (Pipeline, `AgentRun.Queue`, 202), or document the two-step hand-over as the supported
  retry in `AssignTask` and the agent-run flow, and open a domain/API request for a retry command.

---

## Medium

### 6. Repository credentials: `conventions.md` says the opposite of ADR 0036
- Severity: medium
- Where: `docs/api/conventions.md:152` ("Omitting a secret on update keeps the stored one") vs ADR 0036 (full replacement, omitting removes),
  `docs/api/modules/projects.yaml:447-449`, `docs/api/flows/repository-link.md:217`.
- Evidence: true only for the AI provider key (`admin.yaml:350-355`). A client written from `conventions.md` that edits only the branch of a
  repository link silently deletes the stored credential, and the project's agent runs then fail to read the repository.
- Fix: rewrite §8 to name both behaviours explicitly (AI key: kept when omitted; repository credentials: replaced, omission removes). Consider
  the domain "keep credential" request as blocking for UX.

### 7. 413 code: `Files.TooLarge` vs `Tasks.AttachmentTooLarge`
- Severity: medium
- Where: `docs/api/conventions.md:74` vs `docs/api/modules/tasks.yaml:888-898`, `719-720`, ADR 0041.
- Evidence: the table of API-layer codes names `Files.TooLarge`; the operation, its example and ADR 0041 use `Tasks.AttachmentTooLarge`. Clients
  branch on `code`.
- Fix: pick one (`Tasks.AttachmentTooLarge` is a real domain code) and update `conventions.md`.

### 8. R8 is applied with exceptions that `conventions.md` does not mention
- Severity: medium
- Where: R8 ("mutating task operations require `If-Match`"), `docs/api/conventions.md:130-134`, `docs/api/modules/tasks.yaml:8-9`,
  `docs/api/modules/agents.yaml:488-489`, ADR 0039.
- Evidence: `AddComment`, `EditComment`, `AddLink`, `RemoveLink`, `UploadAttachment`, `AddTaskCheckpoint`, `AddTaskSummary` and
  `AnswerRefinementQuestion` mutate the `TaskItem` aggregate (each does `UpdatedAt = now`, so `Version` bumps) but declare no `If-Match`, and
  `RemoveLink`/`EditComment` can race with each other. The only statement is in module comments and in a Proposed ADR; conventions §6 still reads as
  universal. `EditComment` and `RemoveLink` are destructive child edits where a lost update is plausible.
- Fix: state the exception list in `conventions.md` §6; consider requiring `If-Match` on `EditComment` and `RemoveLink`.

### 9. R12 not fully applied: activity entries have no model and no cost
- Severity: medium
- Where: R12, `docs/api/modules/tasks.yaml:810-813`, `1287-1308`.
- Evidence: R12 asks for "input/output tokens, model" and cost when known. `ActivityEntry` exposes `tokenUsage` only. The DECISION is recorded, but
  it is a known R-id gap with no ADR.
- Fix: keep the DECISION, but add it to the "Domain changes requested" list in `coverage.md` as blocking R12 (it is listed as "model and cost on
  activity" at `coverage.md:108`; mark it as a gap against R12, not just a request).

### 10. R11 analyst `rationale` and R7 `reason` are missing or renamed
- Severity: medium
- Where: R11, `docs/api/modules/agents.yaml:875-877`; R7 ("`status`, `escalationKind`, `reason`"), `agents.yaml:780-782`.
- Evidence: the round has no `rationale` (DECISION: not persisted), and the run exposes `failureReason` instead of `reason`.
- Fix: document the renaming in `conventions.md` (or rename to `reason`) and state in ADR 0045 that R11 is only partially delivered.

### 11. `x-domain-command` values are inexact or non-existent
- Severity: medium
- Where: `docs/api/modules/tasks.yaml:162` (`UpdateTask` -> `TaskItem.Move`), `tasks.yaml:436` (`AssignTask` -> `TaskItem.Reassign` only),
  `docs/api/modules/admin.yaml:358` (`ConfigureAiProvider` -> `AiProviderConfig.Update` only), `agents.yaml:426` (`AgentRun.ApproveProposal`,
  absent from `AgentRun.cs`), `tasks.yaml:224` (`MoveTask` -> `TaskTransitions.ForDrag`, a query-like policy, not the command that runs).
- Evidence: `AssignTask` also calls `TaskItem.Assign`; `ConfigureAiProvider` also calls `AiProviderConfig.Configure` (201 path); neither appears in
  `coverage.md`'s matrix, so `Assign` and `Configure` look like uncovered domain commands. `MoveTask` hides five commands behind one name.
  `ApproveProposal` is a method that does not exist.
- Fix: allow a list value (`TaskItem.Assign | TaskItem.Reassign`), or add a documented convention for dispatcher operations; mark the
  non-existent command explicitly (`AgentRun.ApproveProposal (requested)`).

### 12. `coverage.md` contradicts itself and the bundle semantics
- Severity: medium
- Where: `docs/api/coverage.md:95-98` vs `81-83`, `57`, `55`; `coverage.md:98` ("Task title/description edit ... No domain command").
- Evidence: `TaskItem.AddCheckpoint` and `AddSummary` are listed as exposed (`AddTaskCheckpoint`, `AddTaskSummary`) and as not exposed ("Written
  by the Worker"). `TaskItem.PromoteToToDo` is exposed as `PromoteTask` and also listed as "Agent/handler driven". The `UpdateTask` row maps to
  `TaskItem.Move` while a "not exposed" row says task edits have no command. `TaskItem.Assign` and `AiProviderConfig.Configure` appear nowhere.
  `AgentRun.ApproveProposal` is in the exposed matrix though it is not a domain command.
- Fix: reconcile; add `Assign`, `Configure`; move checkpoints/summaries out of "Not exposed" (or remove the POSTs, see 13).

### 13. Humans can write the agent's task memory
- Severity: medium
- Where: `docs/api/modules/agents.yaml:483-493`, `557-566`; `coverage.md:96`; `docs/architecture/state-machines/task-status.md` (no handler row
  that humans call `AddCheckpoint`).
- Evidence: checkpoints/summaries are agent task memory (T-26). The report says they are "written by the Worker", yet two Should POST endpoints
  record them with the caller as `Human` author. That lets any project member inject "Decision" notes that the pipeline later reads as the agent's
  own memory (prompt-injection surface) and doubles the Should scope.
- Fix: either drop the two POSTs (read-only, consistent with `coverage.md:96`) or keep them and state in the description that human entries are
  distinguishable by `author.kind` and are included in agent prompts.

### 14. Unreachable error responses
- Severity: medium
- Where: `agents.yaml:162-165, 204-205` (`Refinement.HumanRequired` 403), `admin.yaml:31, 478-480` (`Identity.CreatorNotAdmin`, `Agents.NotAdmin`),
  `projects.yaml:277-278, 331-332` (`Projects.NotAdmin`), `identity.yaml:226-238` (403 `Identity.UserInactive` on `ChangeMyPassword`).
- Evidence: (a) `RefinementRound.ConfirmScore` fails with `HumanRequired` only for an empty `UserId` (`RefinementRound.cs:152-156`); the Api always
  passes the authenticated id. (b) The `x-authz: Administrator` gate rejects non-admins before the domain is called, so the domain's
  `NotAdmin`/`CreatorNotAdmin` are unreachable; the response always carries the API-layer code. (c) `auth.md:100-101` and `identity.yaml:164`
  say a deactivated user gets 401 on the next request (bearer middleware re-checks `IsActive`), so the 403 `UserInactive` of
  `ChangeMyPassword` (conventions §2.2, `conventions.md:88`) cannot occur.
- Fix: delete the dead responses/examples, or state which layer returns each; keep one code per condition (see 15).

### 15. Three different codes for "caller is not an administrator"
- Severity: medium
- Where: `admin.yaml:478-480` (`Auth.AdminRequired`, `Identity.CreatorNotAdmin`, `Agents.NotAdmin`), `projects.yaml:1023-1024` (`Auth.Forbidden`),
  `projects.yaml:1038-1052` (`Projects.NotAdmin`), ADR 0035 ("`Auth.Forbidden`").
- Evidence: the same condition returns different `code`s in different modules, and `AdminRequired` (admin module) vs `Auth.Forbidden` (projects)
  are two API-layer names for one rule. The bundle has four 403 responses for it: `AdminRequired`, `AdminOnlyForbidden`, `NotAdminForbidden`,
  `Forbidden`.
- Fix: one API-layer code (`Auth.AdminRequired`) for every x-authz Administrator rejection; remove the others from the contract.

### 16. `Identity.UserInactive` has contradictory statuses
- Severity: medium
- Where: `projects.yaml:633-634` (400 with `code: Identity.UserInactive` on `AddTeamMember`) vs `conventions.md:88` (401 on login/refresh/bearer,
  403 on `ChangeMyPassword`).
- Evidence: the same code is a 400, a 401 and a 403 depending on the operation; "clients branch on `code`" cannot hold.
- Fix: use a distinct code for "target user inactive/unknown" in `AddTeamMember` (`Identity.UserNotFound` for unknown; a new code or
  `errors.userId` under `Validation.Failed` for inactive), and keep `UserInactive` for the caller.

### 17. `QueueAnalystRun` guards do not match the domain or the architecture
- Severity: medium
- Where: `docs/api/modules/agents.yaml:217-227`, ADR 0044, `docs/architecture/state-machines/task-status.md` D5 rows 3-4.
- Evidence: (a) `Refinement.MaxRoundsReached` is raised by `RefinementRound.Create` (the Worker/handler), not by `AgentRun.Queue`; the Api would
  have to count rounds itself before queueing, not mentioned. (b) `Agents.TokenBudgetInvalid` is documented as "AI provider not configured", but
  the contract has `Agents.ProviderNotConfigured` for exactly that (`admin.yaml:522-533`); the right result is 404 or 409, not a 400 on the
  caller's input. (c) No guard on task state: nothing prevents an analyst run for a Done or blocked task, and D5 row 4 only describes Backlog tasks.
- Fix: specify the pre-checks (provider configured, rounds left, task in Backlog and not blocked, no active run) with one code each.

### 18. Handler-queued runs are not published after commit, but the contract says they are
- Severity: medium
- Where: `docs/api/flows/reassignment.md:114-118`, ADR 0040 and ADR 0042 ("the run is created in the same unit of work ... a 202 always has a
  readable run"), `docs/architecture/messaging.md:98-101`, `task-status.md` D5 row 7 and gap G1.
- Evidence: the architecture says the run is queued by the in-process handler `QueueRunOnReassignedToAgent` (not by the Api, as the diagram shows:
  `Api->>Domain: AgentRun.Queue`) and that such a run "is not visible to the caller" and is published by the Queued-run sweep until task 2.7. So
  `AssignTask` cannot return the run id/`Location` from the handler without extra plumbing, and the message is delayed by the sweep interval.
- Fix: redraw the diagram with the handler, and add a dependency on task 2.7 (`AgentRunQueued` event + after-commit hook) to the contract, or state
  that `AssignTask` 202 may take up to the sweep interval to start.

### 19. `AssignTask`: unspecified behaviour for tasks outside ToDo (gap G7) and for first assignments
- Severity: medium
- Where: `tasks.yaml:417-435`, `task-status.md` G4, G7.
- Evidence: a human-to-agent reassignment of a Backlog or Review task queues a run whose `StartDoing` handler gets `InvalidTransition` (G7);
  and a first assignment to the agent never starts a run (G4). The operation description mentions G4 but not G7, and the 202 response does not
  say the board may not change.
- Fix: add G7 to the description (and either restrict the hand-over to ToDo/Doing or document the no-op).

### 20. The API-layer code registry is incomplete
- Severity: medium
- Where: `docs/api/conventions.md:91-93`.
- Evidence: the list of "codes introduced by the Api layer" omits `Common.NotFound` (used by 5 shared 404 responses, `projects.yaml:1067`),
  `Concurrency.PreconditionFailed/Required`, `Files.TooLarge`, `Http.*`, `Auth.AdminRequired`, `Auth.Forbidden`, `Agents.RunAlreadyActive`,
  `Agents.ProposalNotFound`, `Agents.ProposalAlreadyApproved`. Also `conventions.md:53` says 5xx always uses `Common.Unexpected` while
  `conventions.md:66` maps `Failure` to 500 with `Common.NullValue`.
- Fix: replace with one table of every non-domain code, its status and owner; fix the 5xx contradiction.

---

## Low

### 21. Flow diagram uses an operationId that does not exist
- Severity: low
- Where: `docs/api/flows/agent-run.md:20` (`ReassignTask`; the operation is `AssignTask`), `agent-run.md:20, 59` ("WS3" labels).
- Fix: `AssignTask`; remove workstream labels.

### 22. Wrong domain signatures / actors in flows
- Severity: low
- Where: `docs/api/flows/reassignment.md:114` (`AgentRun.Queue(kind, taskId, tokenBudget)`; real order is `taskItemId, kind, tokenBudget, limits, now`,
  `AgentRun.cs:84-89`); `refinement.md:133` (`RefinementRound.Create(existingRounds, ...)` lacks the first `taskItemId` argument);
  `refinement.md:130-150` shows the Worker calling `Evaluate`/`PromoteToToDo` where the architecture has the handler
  `EvaluateRefinementOnAnalystSucceeded` (and `Evaluate` of the previous round, R1 of the state-machine doc, is not drawn);
  `reassignment.md:118` and ws3 report name a `QueuedAgentRun` schema that does not exist (the response is `AgentRun`); ADR 0040 says "a minimal
  run reference" while `agents.yaml:636-665` returns the full `AgentRun`.
- Fix: correct the signatures; name handlers; align ADR 0040.

### 23. Mermaid participants are declared inconsistently
- Severity: low
- Where: `agent-run.md:16`, `refinement.md:119`, `repository-link.md:195` declare `participant SQL Server`; `auth.md:14`, `board-move.md`, `reassignment.md`
  use `participant SQL as SQL Server`.
- Fix: use the alias form everywhere (some renderers split the unquoted name at the space).

### 24. Board cards carry no concurrency token
- Severity: low
- Where: `docs/api/flows/board-move.md:159-162`, ADR 0039 consequences, `tasks.yaml:942-982` (`TaskCard`).
- Evidence: every drag needs a `GetTask` first just to read the `ETag`, and a board that is a few seconds old always sends a stale `If-Match`.
- Fix: add `version` (or expose per-card `etag`) to `TaskCard`, or allow `If-Match` to be optional on `MoveTask` with a server-side check of
  `from`.

### 25. `UpdateTask` is a PATCH that only reorders and overlaps `MoveTask.position`
- Severity: low
- Where: `tasks.yaml:148-162, 1130-1138`.
- Evidence: the only patchable field is `position`; `MoveTask` already takes `position`; the documented 400 is `Common.*` (no such domain code; no
  `Common.PositionInvalid`). `Should` while the board drag within a column is Must-level behaviour.
- Fix: state the 400 code (`Validation.Failed`), or remove `UpdateTask` until `TaskItem.Edit` exists.

### 26. Fifteen operations omit the 429 response
- Severity: low
- Where: `GetMe`, `ListUsers`, `GetUser`, `ChangeUserRole`, `DeactivateUser`, `ReactivateUser`, `GetAiProvider`, `ConfigureAiProvider`,
  `ListRefinementRounds`, `GetRefinementRound`, `ListTaskAgentRuns`, `GetAgentRun`, `GetAgentRunProposal`, `ListTaskCheckpoints`,
  `ListTaskSummaries` (bundle `responses`).
- Evidence: all other operations declare 429, and `GetAgentRun` is the polling target, the most likely to be throttled.
- Fix: add `TooManyRequests` or state in `conventions.md` that 429 can occur on any operation.

### 27. `CursorPage.nextCursor` is optional
- Severity: low
- Where: `docs/api/components/common.yaml:123-130`.
- Evidence: `required: [items]` only; the description says null on the last page, and conventions example shows `"nextCursor": null`.
- Fix: `required: [items, nextCursor]`.

### 28. Module-local copies of what should be shared (R "never copy")
- Severity: low
- Where: bundle `components.schemas`: `Role` and `Role-2`, `Score` and `Score-2` (`tasks.yaml:901`, `agents.yaml:688`, `admin.yaml:536`,
  `projects.yaml`), parameters `ProjectId-2`, `TaskId-2`, `UserId-2`; no `# SHARED-CANDIDATE` marker anywhere
  (`grep SHARED-CANDIDATE docs/api` is empty). Two 401 responses: `Unauthorized` (shared) and `Unauthenticated` (identity).
- Evidence: generated clients get `Role2`, `Score2` types.
- Fix: hoist `Role`, `Score`, id path parameters, `Unauthenticated` into `common.yaml`.

### 29. Checkpoint note has no length limit
- Severity: low
- Where: `agents.yaml:1056-1067` (`AddCheckpointRequest.note`) vs EF `CheckpointConfiguration.cs:20` (`HasMaxLength(4000)`).
- Evidence: a longer note passes contract validation and fails at the database. Similar for `RefinementQuestion.text` (2000) in responses only.
- Fix: `maxLength: 4000`.

### 30. Password change leaves every refresh token valid
- Severity: low
- Where: `identity.yaml:195-196`, domain `User.cs:160-170`.
- Evidence: documented DECISION. Security consequence: a stolen session survives a password change, the usual recovery action.
- Fix: request `User.ChangePassword` to revoke tokens (or have the Api call `RevokeAllRefreshTokens` after it) and document it.

### 31. `X-Requested-With` is not in the conventions
- Severity: low
- Where: `identity.yaml:274-281`, ADR 0032; absent from `conventions.md` §3 and `openapi.yaml`.
- Fix: add a sentence to `conventions.md` §3.

### 32. `TestAiProvider` takes its target from stored data
- Severity: low
- Where: `admin.yaml:425-430`, `ConfigureAiProviderRequest.endpoint` (any http/https URL, `admin.yaml:679-684`).
- Evidence: an administrator can make the server call an arbitrary internal URL (SSRF) and see latency and a "sanitized message".
- Fix: note the restriction (administrator only is the mitigation), and require the sanitized message to omit response bodies and addresses.

### 33. ADR 0033 text conflicts with the 403s the contract returns below a project
- Severity: low
- Where: ADR 0033 ("Domain errors of kind Forbidden raised below a project are translated to 404") vs `tasks.yaml:567` (`EditComment` 403
  `NotCommentAuthor`/`AgentCommentImmutable`) and `agents.yaml:204` (`ConfirmRefinementScore` 403).
- Fix: reword the ADR: 403 is allowed when the caller can see the resource.

### 34. R6 body and `AssignTask` request shape
- Severity: low
- Where: R6 (`{ assignee, workingBranch, instruction? }`), `tasks.yaml:1165-1183`.
- Evidence: `workingBranch` is optional in the schema (required only conditionally), `contextNote` is conditionally required, and there is no
  `if/then` in the schema, so codegen produces a type where the required fields are all optional.
- Fix: model the conditions with `oneOf` (first assignment / reassignment) or document them in the `description` of each property (already done)
  and add a JSON-schema `if/then`.

### 35. x-moscow could not be checked against a requirements source
- Severity: low
- Where: all `x-moscow` values; repository has no MoSCoW requirements document (`docs/` contains no priority list).
- Evidence: only internal consistency was checked (counts match; Must operations do not depend on Should ones except `AssignTask`/board
  depending on finding 1's user lookup). `AddTaskCheckpoint`/`AddTaskSummary` (Should) and `ListComments` (Should) support Must flows
  (`AnswerRefinementQuestion` creates a comment the UI cannot list without `ListComments`).
- Fix: link the requirements source in `coverage.md` and re-check; consider raising `ListComments` to Must.
