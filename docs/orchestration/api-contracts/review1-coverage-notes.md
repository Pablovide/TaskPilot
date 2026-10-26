# Review 1: notes for the lead's regeneration of `coverage.md`

Produced by the review 1 fix pass. `coverage.md` was not edited (lead-owned); regenerate it from the new bundle and apply these notes.

## Operation count and MoSCoW changes

- New operation `ListProjectMembers` (`GET /projects/{projectId}/members`, projects, must, `query`, `ProjectAccess`): 64 operations.
- `ListComments` raised from should to must (finding 35). Expected totals after both changes: tasks 7 must / 8 should / 3 could (18),
  projects 14 must / 4 should / 0 could (18); all = 41 must / 19 should / 4 could = 64. Recount from the bundle, do not trust this line.

## Contradictions to fix in `coverage.md` (finding 12)

- `TaskItem.AddCheckpoint` and `TaskItem.AddSummary` ARE exposed (`AddTaskCheckpoint`, `AddTaskSummary`, Should). Remove them from
  "Not exposed" (the "written by the Worker" line). Entries written through the API are human-authored (`author.kind = Human`) and
  included in agent prompts as human-authored notes (finding 13).
- `TaskItem.PromoteToToDo` is exposed as `PromoteTask` AND is handler-driven (`EvaluateRefinementOnAnalystSucceeded` auto-promotes,
  finding 3). `PromoteTask` is the manual retry path after `Tasks.Blocked`. Say both, remove the "Agent/handler driven" only row.
- Add the commands the matrix lacked: `TaskItem.Assign` (`AssignTask` runs `TaskItem.Assign | TaskItem.Reassign`) and
  `AiProviderConfig.Configure` (`ConfigureAiProvider` runs `AiProviderConfig.Configure | AiProviderConfig.Update`).
- `UpdateTask` maps to `TaskItem.Move` (position only). The "task title/description edit: no domain command" row stays, it is a
  different thing; word the two rows so they do not look contradictory.
- `AgentRun.ApproveProposal` does not exist in the domain: list it as `AgentRun.ApproveProposal (requested)`, not as an exposed domain
  command.
- `MoveTask` is `TaskTransitions.ForDrag` (policy); the commands it runs are `StartDoing`, `SendToReview`, `ReturnToDoing`,
  `Complete`, `ReturnToBacklog` (all covered through it).
- `x-domain-command` values may now be `A | B` alternatives (conventions.md section 1); split them when building the matrix.

## Domain / application changes requested (add to "Domain changes requested")

1. R12 gap, blocking R12: `ActivityEntry` records `TokenUsage` only; model name and cost are missing, so R12 ("input/output tokens,
   model, cost when known") is NOT fully delivered. Mark as an explicit gap against R12, not only a request (finding 9).
2. R11 gap: analyst `rationale` is not persisted on `RefinementRound`; R11 is only partially delivered (ADR 0045, finding 10).
3. Refinement (finding 3): make "task already promoted" a domain rule (or give `RefinementRound.ConfirmScore` the task state) so the
   API-layer `Refinement.AlreadyPromoted` becomes a domain code.
4. Agent re-run (finding 5): a retry command, or allow `TaskItem.Reassign` with `SameAssignee` when the last pipeline run is
   terminal (Failed, Cancelled, Escalated). Until then the retry is the two-step hand-over through `AssignTask`.
5. Password change (finding 30): `User.ChangePassword` (or the Api right after it, `RevokeAllRefreshTokens`) should revoke the
   refresh tokens. The current DECISION keeps them valid, so a stolen session survives a password change.
6. Task-status gaps surfaced in `AssignTask`: G7 (human-to-agent hand-over outside ToDo queues a run that fails at `StartDoing`) and
   G4 (a first assignment never queues a run).
7. Task 2.7 dependency (finding 18): the 202 of `AssignTask` carrying the run id depends on the after-commit hook and `AgentRunQueued`
   event; until then the Queued-run sweep publishes the run.
8. Existing requests that stay: `Agents.RunAlreadyActive`, `Agents.ProposalNotFound`, `Agents.ProposalAlreadyApproved`,
   `AgentRun.ApproveProposal`, `TaskItem.Edit(title, description)`, keep-credential on `Project.UpdateRepositoryLink`.

## Requirements source (finding 35)

No requirements document with MoSCoW priorities exists in the repository (`docs/` has no priority list), so `x-moscow` could only be
checked for internal consistency. Say so in `coverage.md` instead of linking a source. `ListComments` was raised to Must because
`AnswerRefinementQuestion` creates a comment the UI could not list otherwise.

## Facts the regeneration must reflect

- Error codes changed: one `Auth.AdminRequired` for every administrator rejection (finding 15); `Tasks.AttachmentTooLarge` only (no
  `Files.TooLarge`); run field `reason` instead of `failureReason`; `AddTeamMember` returns 404 `Identity.UserNotFound` and 400
  `Validation.Failed`; `QueueAnalystRun` has four 409 pre-check codes.
- `If-Match` is now also required on `EditComment` and `RemoveLink`.
- `TaskCard` has `version`.
- `Role`, `Score`, `ProjectId`/`TaskId`/`UserId` and `Unauthenticated` are shared in `components/common.yaml`.
