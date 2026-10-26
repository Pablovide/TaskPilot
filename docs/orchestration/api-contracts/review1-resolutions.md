# Review 1 resolutions (lead decisions)

Findings are numbered as in `review1.md`. The fix pass may edit any file under `docs/api`, `docs/adr` (ADRs 0030-0045 only) and
`docs/orchestration/api-contracts/ws*-report.md` (only to correct stale facts). It must not edit `src/`, `web/`, `redocly.yaml`,
`docs/orchestration/api-contracts/status.md` or `review1.md`. After editing run lint on every module and on the root, re-bundle
(`npx @redocly/cli@latest bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml`), lint the bundle (0 errors, 0 warnings),
and regenerate nothing else by hand that the lead owns unless listed here. R-ids are not changed.

| # | Resolution |
|---|---|
| 1 | FIX. Add `ListProjectMembers` `GET /projects/{projectId}/members` in projects.yaml: `x-authz: ProjectAccess`, `x-moscow: must`, `x-domain-command: query`, returns users reachable through the teams granted access, items `{ id, displayName, isActive }` only (no email), cursor-paginated (R9). Add an `ADR 0037` addendum paragraph (no new ADR number needed). Mention it in conventions.md where Actor ids are explained. |
| 2 | FIX. Cookie name `tp_refresh` everywhere; keep one definition of the scheme (root openapi.yaml owns it; identity.yaml must not redefine it differently). |
| 3 | DECIDE (b): auto-promotion by the handler stays (architecture is authoritative). `ConfirmRefinementScore` is only valid while the round is Ready and the task is still in Backlog; otherwise 409 `Refinement.AlreadyPromoted` (API-layer code). `PromoteTask` is documented as the manual retry path after `Tasks.Blocked`. Fix descriptions, examples, refinement.md and the code registry. Add a domain/application request to the coverage "requested changes" list. |
| 4 | FIX. For `MoveTask`, apply `TaskItem.Move(position)` before the status command, and ignore `position` when `to` is `Done`. Update description, board-move.md and ADR 0038 if it says otherwise. |
| 5 | FIX by documentation: the supported retry of a failed/cancelled/escalated pipeline run is the two-step hand-over (assign to a human, then back to the agent); say so in `AssignTask`, agent-run.md and ADR 0040. Add a domain request: retry command / allow `SameAssignee` when the last run is terminal. No new endpoint. |
| 6 | FIX. conventions.md section on secrets: AI provider key kept when omitted; repository credentials replaced, omission removes (ADR 0036). |
| 7 | FIX. Use `Tasks.AttachmentTooLarge` everywhere; remove `Files.TooLarge`. |
| 8 | FIX by documentation: list the operations without `If-Match` in conventions.md and ADR 0039, with the reason. Additionally REQUIRE `If-Match` on `EditComment` and `RemoveLink`. |
| 9 | FIX. Mark R12 model/cost as an explicit gap against R12 in coverage.md "requested changes" (the lead regenerates coverage.md: add the note to `docs/orchestration/api-contracts/review1-coverage-notes.md` instead of editing coverage.md). |
| 10 | FIX. Rename run `failureReason` to `reason` (R7). State in ADR 0045 that R11 `rationale` is not delivered until the domain persists it. |
| 11 | FIX. `x-domain-command` may list alternatives separated by ` | ` (document this in conventions.md). `AssignTask`: `TaskItem.Assign | TaskItem.Reassign`; `ConfigureAiProvider`: `AiProviderConfig.Configure | AiProviderConfig.Update`; `MoveTask`: `TaskTransitions.ForDrag` stays and the description lists the five commands it can run; `ApproveAgentRunProposal`: `AgentRun.ApproveProposal (requested)`; `UpdateTask`: `TaskItem.Move`. |
| 12 | LEAD regenerates coverage.md from the new bundle and the findings; the fix pass only reports contradictions it finds in a notes file `docs/orchestration/api-contracts/review1-coverage-notes.md` (checkpoints/summaries are exposed; `PromoteToToDo` is exposed as `PromoteTask` AND handler-driven; add `TaskItem.Assign`, `AiProviderConfig.Configure`). |
| 13 | DOCUMENT: keep the two Should POSTs; state in their descriptions that human entries are distinguishable by `author.kind` and are included in agent prompts as human-authored notes. |
| 14 | FIX. Remove unreachable responses/examples (`Refinement.HumanRequired`, domain `NotAdmin`/`CreatorNotAdmin` variants where the x-authz gate returns first, 403 `UserInactive` on `ChangeMyPassword`). |
| 15 | FIX. One API-layer code `Auth.AdminRequired` (403) for every `x-authz: Administrator` rejection, one shared response. |
| 16 | FIX. `AddTeamMember`: unknown user 404 `Identity.UserNotFound`; inactive user 400 `Validation.Failed` with `errors.userId`. `Identity.UserInactive` stays 401 for the caller only. |
| 17 | FIX. Specify `QueueAnalystRun` pre-checks, each with one code: provider configured (409 `Agents.ProviderNotConfigured`), rounds left (409 `Refinement.MaxRoundsReached`), task in Backlog and not blocked (409 `Tasks.InvalidTransition`), no active run (409 `Agents.RunAlreadyActive`). Drop `TokenBudgetInvalid` as the not-configured code. |
| 18 | FIX. Redraw reassignment.md with the in-process handler `QueueRunOnReassignedToAgent`; state in ADR 0040/0042 that the 202 depends on the after-commit hook of task 2.7 and that start may wait for the sweep until then. |
| 19 | FIX. Document G7 (non-ToDo hand-over) and G4 (first assignment never runs) in `AssignTask`. |
| 20 | FIX. conventions.md: one table of every non-domain code with status and owner; fix the 5xx contradiction (`Common.Unexpected` for unhandled; state what `Failure` maps to). |
| 21-23 | FIX (operationId, signatures/actors, alias `participant SQL as SQL Server`). |
| 24 | FIX. Add `version` (integer) to `TaskCard`; ETag is `"<version>"`. Document in ADR 0039 and board-move.md. |
| 25 | FIX. State the 400 code `Validation.Failed`; keep the operation. |
| 26 | FIX. Add shared `TooManyRequests` to the 15 operations. |
| 27 | LEAD (done in common.yaml). |
| 28 | FIX. Hoist `Role`, `Score` into `common.yaml` schemas, shared `ProjectId`/`TaskId`/`UserId` path parameters and `Unauthenticated` response (with `WWW-Authenticate`); replace local copies; the pass MAY edit common.yaml for this. |
| 29 | FIX. `maxLength: 4000` for checkpoint note; also bound other free-text request fields to the EF limits. |
| 30 | DOCUMENT: keep the DECISION, add the domain request (revoke tokens on password change) to the coverage notes file. |
| 31 | FIX in conventions.md section on auth. |
| 32 | FIX. Add the SSRF/sanitization note to `TestAiProvider`. |
| 33 | FIX. Reword ADR 0033. |
| 34 | ACCEPT. Conditional requireds stay documented in descriptions; no `if/then` (codegen support is uneven). |
| 35 | ACCEPT with one change: raise `ListComments` to must. Note in coverage notes that no requirements document exists. |
