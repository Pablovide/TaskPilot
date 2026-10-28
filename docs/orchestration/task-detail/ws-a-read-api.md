# TD-A: task detail read API (agent: Claude Code)

Read `docs/orchestration/task-detail/contract.md` first. Branch `feat/task-detail-a` from `feat/task-detail`.
You own: `Domain.Contracts` read models + ports (`Tasks/Queries/ITaskReadStore`, `TaskDetailReadModel`, comment/activity read models),
`Domain.Impl` `Tasks/Queries/TaskQueries` + its registration in `AddDomain`, `Infrastructure.Impl/Queries/TaskReadStore.cs` (+ registration
in `AddReadQueries`; reuse `ProjectVisibility.VisibleTo`; avoid N+1; EF cannot translate nested value-object joins, resolve display
names in a second query as `BoardReadStore` does), Api `Controllers/Tasks/{TasksController (GetTask only), CommentsController
(ListComments only), ActivityController (ListTaskActivity only)}`, `Contracts/Tasks/*` additive fields and mappings, `docs/api/**`,
tests (Domain.Tests for `TaskQueries`: visibility matrix admin/member/outsider, missing task, comment ordering, activity ordering,
agent display name; Api.Tests only if needed), ADR 0067 (task detail read model; Proposed), report
`docs/orchestration/task-detail/ws-a-report.md`. Do not touch `web/`.
Acceptance: from `src/` `dotnet build TaskPilot.slnx -c Release` 0 warnings, `dotnet format TaskPilot.slnx --verify-no-changes`,
`dotnet test TaskPilot.slnx -c Release` all green. Do not start the Api or long-running processes. Commit with the caveman-commit
skill, no agent attribution, no Co-Authored-By, never push. Never ask the user; record DECISION lines in the report. Then worker_done.
