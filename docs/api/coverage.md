# API coverage

Generated from `docs/api/dist/openapi.bundled.yaml` plus the workstream reports in `docs/orchestration/api-contracts/`.
Domain command to operationId matrix. Public domain commands with no operation are listed with the reason.

## Operations by module and MoSCoW

| Module | must | should | could | total |
|---|---|---|---|---|
| identity | 4 | 1 | 0 | 5 |
| admin | 7 | 2 | 0 | 9 |
| projects | 14 | 6 | 0 | 20 |
| tasks | 7 | 9 | 3 | 19 |
| agents | 12 | 4 | 0 | 16 |
| **all** | 44 | 22 | 3 | 69 |

## Exposed commands

| Module | operationId | Method | Path | MoSCoW | Domain command | x-authz |
|---|---|---|---|---|---|---|
| identity | `Login` | POST | `/auth/login` | must | `User.IssueRefreshToken` | Anonymous |
| identity | `RefreshSession` | POST | `/auth/refresh` | must | `User.RotateRefreshToken` | Anonymous |
| identity | `Logout` | POST | `/auth/logout` | must | `User.RevokeAllRefreshTokens` | Anonymous |
| identity | `GetMe` | GET | `/me` | must | `query` | Authenticated |
| identity | `ChangeMyPassword` | PUT | `/me/password` | should | `User.ChangePassword` | Authenticated |
| admin | `CreateUser` | POST | `/admin/users` | must | `User.Create` | Administrator |
| admin | `ListUsers` | GET | `/admin/users` | must | `query` | Administrator |
| admin | `GetUser` | GET | `/admin/users/{userId}` | must | `query` | Administrator |
| admin | `ChangeUserRole` | PUT | `/admin/users/{userId}/role` | must | `User.ChangeRole` | Administrator |
| admin | `DeactivateUser` | POST | `/admin/users/{userId}/deactivation` | must | `User.Deactivate` | Administrator |
| admin | `ReactivateUser` | POST | `/admin/users/{userId}/reactivation` | should | `User.Reactivate` | Administrator |
| admin | `GetAiProvider` | GET | `/admin/ai-provider` | must | `query` | Administrator |
| admin | `ConfigureAiProvider` | PUT | `/admin/ai-provider` | must | `AiProviderConfig.Configure | AiProviderConfig.Update` | Administrator |
| admin | `TestAiProvider` | POST | `/admin/ai-provider/test` | should | `query` | Administrator |
| projects | `ListProjects` | GET | `/projects` | must | `query` | Authenticated |
| projects | `CreateProject` | POST | `/projects` | must | `Project.Create` | Administrator |
| projects | `GetProject` | GET | `/projects/{projectId}` | must | `query` | ProjectAccess |
| projects | `ArchiveProject` | POST | `/projects/{projectId}/archival` | should | `Project.Archive` | Administrator |
| projects | `UnarchiveProject` | DELETE | `/projects/{projectId}/archival` | should | `Project.Unarchive` | Administrator |
| projects | `ListProjectAccess` | GET | `/projects/{projectId}/access` | must | `query` | ProjectAccess |
| projects | `GrantProjectAccess` | POST | `/projects/{projectId}/access` | must | `Project.GrantAccess` | Administrator |
| projects | `RevokeProjectAccess` | DELETE | `/projects/{projectId}/access/{teamId}` | must | `Project.RevokeAccess` | Administrator |
| projects | `ListProjectMembers` | GET | `/projects/{projectId}/members` | must | `query` | ProjectAccess |
| projects | `GetProjectRepository` | GET | `/projects/{projectId}/repository` | must | `query` | ProjectAccess |
| projects | `LinkProjectRepository` | POST | `/projects/{projectId}/repository` | must | `Project.LinkRepository` | ProjectAccess |
| projects | `UpdateProjectRepository` | PUT | `/projects/{projectId}/repository` | should | `Project.UpdateRepositoryLink` | ProjectAccess |
| projects | `UnlinkProjectRepository` | DELETE | `/projects/{projectId}/repository` | should | `Project.UnlinkRepository` | ProjectAccess |
| projects | `SyncProjectRepository` | POST | `/projects/{projectId}/repository/sync` | should | `Project.MarkSyncQueued` | ProjectAccess |
| projects | `ListProjectRepositoryBranches` | GET | `/projects/{projectId}/repository/branches` | should | `query` | ProjectAccess |
| projects | `ListTeams` | GET | `/teams` | must | `query` | Authenticated |
| projects | `CreateTeam` | POST | `/teams` | must | `Team.Create` | Administrator |
| projects | `GetTeam` | GET | `/teams/{teamId}` | must | `query` | Authenticated |
| projects | `AddTeamMember` | POST | `/teams/{teamId}/members` | must | `Team.AddMember` | Administrator |
| projects | `RemoveTeamMember` | DELETE | `/teams/{teamId}/members/{userId}` | must | `Team.RemoveMember` | Administrator |
| tasks | `GetBoard` | GET | `/projects/{projectId}/board` | must | `query` | ProjectAccess |
| tasks | `CreateTask` | POST | `/projects/{projectId}/tasks` | must | `TaskItem.Create` | ProjectAccess |
| tasks | `GetTask` | GET | `/tasks/{taskId}` | must | `query` | ProjectAccess |
| tasks | `UpdateTask` | PATCH | `/tasks/{taskId}` | should | `TaskItem.EditDetails | TaskItem.Move` | ProjectAccess |
| tasks | `MoveTask` | POST | `/tasks/{taskId}/moves` | must | `TaskTransitions.ForDrag` | ProjectAccess |
| tasks | `PromoteTask` | POST | `/tasks/{taskId}/promotion` | must | `TaskItem.PromoteToToDo` | ProjectAccess |
| tasks | `BlockTask` | POST | `/tasks/{taskId}/block` | should | `TaskItem.FlagBlocked` | ProjectAccess |
| tasks | `UnblockTask` | POST | `/tasks/{taskId}/unblock` | should | `TaskItem.ClearBlock` | ProjectAccess |
| tasks | `AssignTask` | PUT | `/tasks/{taskId}/assignee` | must | `TaskItem.Assign | TaskItem.Reassign` | ProjectAccess |
| tasks | `ListComments` | GET | `/tasks/{taskId}/comments` | must | `query` | ProjectAccess |
| tasks | `AddComment` | POST | `/tasks/{taskId}/comments` | should | `TaskItem.AddComment` | ProjectAccess |
| tasks | `EditComment` | PATCH | `/tasks/{taskId}/comments/{commentId}` | could | `TaskItem.EditComment` | ProjectAccess |
| tasks | `AddLink` | POST | `/tasks/{taskId}/links` | could | `TaskItem.AddLink` | ProjectAccess |
| tasks | `RemoveLink` | DELETE | `/tasks/{taskId}/links/{linkId}` | could | `TaskItem.RemoveLink` | ProjectAccess |
| tasks | `ListAttachments` | GET | `/tasks/{taskId}/attachments` | should | `query` | ProjectAccess |
| tasks | `UploadAttachment` | POST | `/tasks/{taskId}/attachments` | should | `TaskItem.AddAttachment` | ProjectAccess |
| tasks | `RemoveAttachment` | DELETE | `/tasks/{taskId}/attachments/{attachmentId}` | should | `TaskItem.RemoveAttachment` | ProjectAccess |
| tasks | `DownloadAttachment` | GET | `/tasks/{taskId}/attachments/{attachmentId}/content` | should | `query` | ProjectAccess |
| tasks | `ListTaskActivity` | GET | `/tasks/{taskId}/activity` | should | `query` | ProjectAccess |
| agents | `ListRefinementRounds` | GET | `/tasks/{taskId}/refinement-rounds` | must | `query` | ProjectAccess |
| agents | `GetRefinementRound` | GET | `/refinement-rounds/{roundId}` | must | `query` | ProjectAccess |
| agents | `AnswerRefinementQuestion` | POST | `/refinement-rounds/{roundId}/questions/{questionId}/answer` | must | `RefinementRound.AnswerQuestion` | ProjectAccess |
| agents | `ConfirmRefinementScore` | PUT | `/refinement-rounds/{roundId}/confirmed-score` | must | `RefinementRound.ConfirmScore` | ProjectAccess |
| agents | `QueueAnalystRun` | POST | `/tasks/{taskId}/analyst-runs` | must | `AgentRun.Queue` | ProjectAccess |
| agents | `ListTaskAgentRuns` | GET | `/tasks/{taskId}/agent-runs` | must | `query` | ProjectAccess |
| agents | `GetAgentRun` | GET | `/agent-runs/{runId}` | must | `query` | ProjectAccess |
| agents | `CancelAgentRun` | POST | `/agent-runs/{runId}/cancellation` | must | `AgentRun.Cancel` | ProjectAccess |
| agents | `RetryAgentRun` | POST | `/agent-runs/{runId}/retry` | must | `AgentRun.Queue` | ProjectAccess |
| agents | `GetAgentRunProposal` | GET | `/agent-runs/{runId}/proposal` | must | `query` | ProjectAccess |
| agents | `DownloadAgentRunProposalPatch` | GET | `/agent-runs/{runId}/proposal/patch` | must | `query` | ProjectAccess |
| agents | `RetryAgentRunDelivery` | POST | `/agent-runs/{runId}/delivery/retry` | must | `AgentDelivery.Retry` | ProjectAccess |
| agents | `ListTaskCheckpoints` | GET | `/tasks/{taskId}/checkpoints` | should | `query` | ProjectAccess |
| agents | `AddTaskCheckpoint` | POST | `/tasks/{taskId}/checkpoints` | should | `TaskItem.AddCheckpoint` | ProjectAccess |
| agents | `ListTaskSummaries` | GET | `/tasks/{taskId}/summaries` | should | `query` | ProjectAccess |
| agents | `AddTaskSummary` | POST | `/tasks/{taskId}/summaries` | should | `TaskItem.AddSummary` | ProjectAccess |

`x-domain-command` may list alternatives (`A | B`); each alternative is a covered command. `MoveTask` is the `TaskTransitions.ForDrag` policy and runs `StartDoing`, `SendToReview`, `ReturnToDoing`, `Complete`, `ReturnToBacklog` or `ReturnToToDo`.
Requirements source: no document with MoSCoW priorities exists in the repository, so `x-moscow` was only checked for internal consistency.

## Implementation status (runtime, after tasks 3.7 + 3.8)

Derived from the controllers: an operation is implemented when its action no longer returns `NotImplementedYet()` (501
`Common.NotImplemented`). 69 operations since the post-3.8 batch added `RemoveAttachment` and `RetryAgentRun` (both implemented by that batch: **66 of 69 implemented**); 67 after 3.7/3.8 added `DownloadAgentRunProposalPatch`. 64 of 67 operations are implemented (38 after 3.2, + 5 in 3.4, + 3 in 3.5a phase 1, + 6 in 3.5b, + 8 in 3.6, + 4 in 3.7/3.8: `GetAgentRunProposal`, `DownloadAgentRunProposalPatch`, `ListTaskSummaries`, `AddTaskSummary`; `AssignTask` was already counted and now also serves the agent paths). The prompt of 3.7/3.8 expected 65; the real count is 64 because `AssignTask` was not a 501 operation before (only its agent branch was).

| Status | Operations |
|---|---|
| Implemented in 2.7 (walking skeleton) | `Login`, `RefreshSession`, `Logout`, `GetMe`, `ListProjects`, `GetBoard` |
| Implemented in task detail (2.7 extension) | `GetTask`, `ListComments`, `ListTaskActivity` |
| Implemented in 3.1 (Kanban backend) | `CreateTask`, `UpdateTask` (title, description, position), `MoveTask` (incl. manual Backlog -> ToDo with `score`, ADR 0069), `PromoteTask` (needs Ready rounds, reachable with 3.6), `BlockTask`, `UnblockTask`, `AssignTask` (human assignee only), `AddComment`, `EditComment` |
| Implemented in 3.7/3.8 | `AssignTask` agent paths (human -> agent hand-over and first assignment to the agent: 202 with the queued Pipeline run; agent -> human refused with 409 `Tasks.AgentRunActive` while a run is active, ADR 0127), `GetAgentRunProposal`, `DownloadAgentRunProposalPatch`, `ListTaskSummaries`, `AddTaskSummary` (ADR 0132) |
| Implemented in 3.4 (attachments, links, activity) | `UploadAttachment` (streamed multipart, 10 MiB, 413 before buffering, ADR 0090), `ListAttachments`, `DownloadAttachment` (always `attachment`, `nosniff`), `AddLink` (same-project target, `Tasks.LinkTargetInvalid`, ADR 0091), `RemoveLink` (If-Match). `ListTaskActivity` (since 2.7) now returns entries written by the in-process handlers (ADRs 0086, 0089) |
| Implemented in 3.6 (analyst agent + shared runtime; ADRs 0113-0122) | `QueueAnalystRun` (202, pre-checks of C11, budget from the provider config), `ListRefinementRounds` (with `analyst` availability), `GetRefinementRound`, `AnswerRefinementQuestion` (`RefinementAnswerResult`, re-evaluation after the last answer), `ConfirmRefinementScore`, `ListTaskAgentRuns`, `GetAgentRun` (`Retry-After` while active), `CancelAgentRun` (cooperative, `Agents.RunNotActive`). `GetBoard` cards carry `activeRun` |
| Implemented in the post-3.8 fixes (ADRs 0135-0144) | `RemoveAttachment` (204, `If-Match` required, file deleted after the commit, orphan cleanup on Api start, ADR 0136/0142), `RetryAgentRun` (202 + the new run, C10 pre-check order, ADR 0141). Changed: `MoveTask` (C2 table: ToDo/Backlog from any status, Done reopen, optional `score`, 409 `Tasks.AgentRunActive` on a status change while a run is active, ADR 0135/0142), `QueueAnalystRun` (optional body `{ mode: normal \| retry }`, ADR 0139), `AssignTask` (`contextNote` optional and deprecated, ADR 0137), `GetAgentRun` (`trigger`, `retryOf`, `failureDetail`) |
| Extended by 9b, the Full pipeline profile (ADR 0162; no new operation, still 69) | `GetAgentRun`: stage `detail` gains `architect` (`designNotes`) and `tester` (`outcome`, `testSummary`), `profile` can be `Full`. `GetAgentRunProposal`: `designNotes` (empty in Minimal); in Full `testSummary` starts with the fixed static-validation line. `AssignTask` and `RetryAgentRun` queue runs with the configured profile |
| Changed by git delivery (ADR 0164; still 69 operations) | `ApproveAgentRunProposal` removed: the approval happens in the pull request. `RetryAgentRunDelivery` added. `GetProjectRepository`, `LinkProjectRepository`, `UpdateProjectRepository`: `allowAgentPush`. `GetAgentRun` and the other run responses: `delivery`. `GetBoard`: `delivery` on the card |
| Still 501 | `RetryAgentRunDelivery` (git delivery WS3), `ListTaskCheckpoints` and `AddTaskCheckpoint` (8b, Should) |
| Implemented in 3.2 (users, RBAC) | `ChangeMyPassword`, `CreateUser`, `ListUsers`, `GetUser` (with teams, ADR 0075), `ChangeUserRole`, `DeactivateUser`, `ReactivateUser`, `CreateProject`, `GetProject`, `ArchiveProject`, `UnarchiveProject`, `ListProjectAccess`, `GrantProjectAccess`, `RevokeProjectAccess`, `ListProjectMembers`, `ListTeams`, `CreateTeam`, `GetTeam`, `AddTeamMember`, `RemoveTeamMember`. Every action's authorization level is pinned to `x-authz` by `AuthorizationParityTests` (ADR 0072) |
| Implemented in 3.5a phase 1 (AI provider, Ollama) | `GetAiProvider` (404 `Agents.ProviderNotConfigured` until configured), `ConfigureAiProvider` (upsert 201/200, write-only AES-GCM-protected `apiKey`, 409 after lost save races), `TestAiProvider` (real structured completion through `ILlmClient`, fixed sanitized messages, 5 per minute per administrator). Commercial is stored but answers "not supported yet" until phase 2 (Anthropic API) |
| Implemented in 3.5b (Git repository access; ADRs 0103-0111) | `GetProjectRepository`, `LinkProjectRepository`, `UpdateProjectRepository`, `UnlinkProjectRepository`, `SyncProjectRepository`, `ListProjectRepositoryBranches` |
| Not built (Won't for the MVP) | task deletion, comment deletion: neither the domain nor the contract has them |
| Contract extended for the Claude Code CLI provider (ADR 0145) | `ConfigureAiProvider` / `GetAiProvider`: kind `ClaudeCodeCli`, `credentialKind`, `maxUsdPerCall`, 400 `Agents.EndpointNotAllowed` / `Agents.CredentialKindRequired` / `Agents.MaxUsdInvalid`; `TestAiProvider`: three more fixed messages |

### Used by the web UI (task 3.3)

The 3.1 task operations now have a client in `web/` (ADRs 0080, 0082, 0084). `If-Match` column: what the web sends.

| Operation | Web UI | If-Match from |
|---|---|---|
| `GetBoard`, `GetTask`, `ListComments`, `ListTaskActivity` | board, task detail (read, since 2.7) | - (`GetTask` `ETag` is kept for later writes) |
| `CreateTask` | board "+ New task" dialog | none (contract) |
| `MoveTask` | board drag and drop, keyboard drag, "Move to..." menu, Backlog -> ToDo score dialog | board card `version` |
| `UpdateTask` | board reorder inside a column (`position`); task detail title / description edit | card `version` / task `ETag` |
| `AssignTask` | task detail Assign / Reassign (human, and the AI Agent step of dialog 05 since 3.7/3.8: instruction, branch); board drop on Doing without assignee | task `ETag` / card `version` |
| `BlockTask`, `UnblockTask` | task detail "Flag as blocked" / "Clear block" | task `ETag` |
| `AddComment` | task detail composer and Reply (`replyTo`) | none (contract) |
| `EditComment` | task detail Edit on the current user's own human comments | task `ETag` (ADR 0039) |
| `ListProjectMembers` | assignee picker (active members) | - |
| `PromoteTask` | task detail refinement section: "Promote" on a Ready round of a task still in Backlog (3.6) | task `ETag` |
| `QueueAnalystRun`, `CancelAgentRun`, `GetAgentRun` (polled every 2 s), `ListTaskAgentRuns` | task detail refinement section (3.6) | none |
| `ListRefinementRounds`, `AnswerRefinementQuestion`, `ConfirmRefinementScore` | task detail refinement section (3.6) | none / per contract |

## Not exposed

| Domain command | Reason |
|---|---|
| `User.CreateInitialAdmin` | Bootstrap by seeding; no administrator exists to call an API |
| `RefreshToken.Revoke` | Internal; only `RevokeAllRefreshTokens` is reachable (logout) |
| `Project.MarkSyncStarted`, `Project.RecordSyncSucceeded`, `Project.RecordSyncFailed`, `Project.ReserveTaskNumber` | Worker or task-creation internals, no actor |
| `Project.HasAccess`, `Team.HasMember` | Queries used for authorization |
| Project rename/description/key edit, team rename/delete | No domain method |
| `TaskItem.StartDoing`, `SendToReview`, `ReturnToDoing`, `Complete`, `ReturnToBacklog`, `ReturnToToDo` | Reached only through `MoveTask` (R5) |
| `TaskItem.EscalateForMissingContext` | Agent-driven; a human drag never maps to it (ADR 0015) |
| `TaskItem.PromoteToToDo` (automatic) | Also run by the Worker's `AnalystRunHandler` in the unit of work that makes the round Ready (3.6); `PromoteTask` is the manual retry path after `Tasks.Blocked` |
| `ActivityEntry.Create` | Written by in-process event handlers; API reads only |
| Task title/description edit (`TaskItem.Edit`), comment/attachment/task delete, manual score change | No domain command (`UpdateTask` patches `position` only) |
| `AgentRun.Start`, `Interrupt`, `Heartbeat`, `AddUsage`, `RecordPromptTemplate`, `RecordStage`, `Succeed`, `Fail`, `Escalate`, `Cancel` (executor, after a request) | Driven by the Worker (executor and sweeper, 3.6) |
| `RefinementRound.Create`, `Evaluate`, `ToReadyRefinement` | Worker commands of `AnalystRunHandler` (3.6) |
| `AgentDelivery.StartAttempt`, `Interrupt`, `RecordCommit`, `MarkPushed`, `MarkDelivered`, `MarkConflict`, `Fail`, `FailPullRequest` | Driven by the Worker (ADR 0164) |

## Domain changes requested by the workstreams

Not edited in this task; see each `ws<N>-report.md` and `review1-coverage-notes.md`.

- (Closed in 3.5a phase 1: R12, `ActivityEntry.Model` and `EstimatedCostUsd` with the `ILlmPricing` port; entries are written by the agents of 3.6/3.7.)
- (Closed in 3.6 WS0: the analyst `rationale` is persisted on `RefinementRound`, with `EvaluationRationale` and the producing / evaluating run ids, ADR 0114.)
- `ErrorType.Unauthenticated` (or confirm the Api owns 401), `IdentityErrors.InvalidCredentials`, single-token revoke (closed in 3.5a: `AgentErrors.ProviderNotConfigured`). (Closed in 3.2: `IdentityErrors.UserNotFound`; refresh tokens revoked on password and role change, ADR 0073.)
- (Closed in 3.5b: the keep / replace / clear option of `Project.UpdateRepositoryLink`, ADR 0103.) Project edit method (Won't in 3.2: project rename/edit, team rename/delete, user hard delete, self-registration).
- `TaskItem.Edit(title, description, now)`; `TaskErrors.TaskNotFound`. (Closed in 3.4: `TaskErrors.AttachmentNotFound`, plus `AttachmentContentMissing` and `LinkTargetInvalid`.)
- (Dropped by ADR 0164: `ProposalAlreadyApproved` and `AgentRun.ApproveProposal`; approval happens in the pull request.) (Closed in 3.6 WS0: `AgentErrors.RunAlreadyActive`, plus `AgentErrors.RunNotActive`; closed in 3.7/3.8: `Agents.ProposalNotFound` (404, ADR 0132).)
- A retry command or `SameAssignee` relaxation after a terminal pipeline run: closed post-3.8 by `RetryAgentRun` (ADR 0141); `SameAssignee` stays. (Earlier closed item in 3.6 WS0: `Refinement.AlreadyPromoted` is a DomainError; the application still checks the task status because the round cannot see it.)
- (Closed in 3.7/3.8: the `AssignTask` 202 carries the queued run, published after commit by the hand-over service (ADR 0127); gap G4 (first assignment to the agent = `Assign(caller)` + `Reassign(Agent)`) and G7 (hand-over allowed only from ToDo or Doing, `Tasks.AgentHandoverNotAllowed`) of `task-status.md`.)
