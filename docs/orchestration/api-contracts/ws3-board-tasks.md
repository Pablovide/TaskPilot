# WS3: Board + tasks

Read first: `AGENTS.md`, `docs/orchestration/api-contracts/decisions.md` (R1-R14 and shared rules, binding),
`docs/api/components/common.yaml`, `docs/architecture/README.md` and what it indexes, `docs/adr/README.md`,
`docs/domain/domain-model.md`, `docs/domain/rule-coverage.md`, `docs/db/schema.md`, and the C# domain in `src/TaskPilot.Domain`.
Design task: no controllers, DTOs or C# changes.

## Owns
- docs/api/modules/tasks.yaml (board, tasks, moves, block/unblock, assignee, comments, links, attachments, activity)

## Flows
- docs/api/flows/board-move.md, docs/api/flows/reassignment.md

## ADR range
0038-0041. Minimum: commands-not-CRUD + single move endpoint (R5); optimistic concurrency (R8, Proposed).

## Scope
TaskItem aggregate and TaskTransitions policy (ADR 0015-0017: Done terminal, blocked tasks go back only, Backlog->ToDo only via promote), board projection (R9), PATCH merge-patch of editable fields, moves, block/unblock, promotion, assignee (R6, 202 + Location for human->agent), comments, links, attachments (R13), activity with token usage (R12). Check docs/db/schema.md for a version/rowversion column for R8; if absent record DECISION and a request to the lead. Agent runs themselves belong to WS4; reference their id/schema from tasks.yaml only through the AgentRun resource URL, and mark any shared schema SHARED-CANDIDATE.

## Acceptance
- `npx @redocly/cli@latest lint` on each owned module file: 0 errors, 0 warnings.
- Every public domain command in your area is either an operationId or listed under "Domain commands NOT exposed and why".
- Report committed at `docs/orchestration/api-contracts/ws3-report.md`; commit all owned files on your branch.
