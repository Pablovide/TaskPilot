# WS5b - E2E specs: pipeline API and hand-over UI (agent: Claude Code)

Read `docs/orchestration/agent-pipeline/shared-rules.md` first: it is part of this brief. Work in the worktree Orca gave you,
branched from the integrated `feat/agent-pipeline`. The lead has the stack running with the e2e override (`docker compose -f
docker-compose.yml -f docker-compose.e2e.yml up --build -d`, with `RateLimiting__Login__PermitLimit=200` and
`RateLimiting__Refresh__PermitLimit=600`); if it is not healthy, start it the same way from your worktree. ADR: 0134 (spec part;
WS5a wrote the stub part).

## You OWN (exclusive)

- `web/e2e/api-pipeline.spec.ts`, `web/e2e/agent-handover-ui.spec.ts`, helpers in `web/e2e/support.ts`, pure-helper tests in
  `web/e2e/logic.spec.ts` for the WS4 helpers (diff parsing, stage chip label, patch filename, activity copy of the three new
  types), `docs/orchestration/agent-pipeline/screens/**`, ADR 0134 spec part, `docs/orchestration/agent-pipeline/ws5b-report.md`.

## Work (P12, C24-C26)

Specs needing outbound network (linking and syncing `octocat/Hello-World`) follow the 3.5b pattern (skip with a reason when the
network is off). API spec cases (each a named test): hand over a ToDo task -> 202 -> stages recorded -> task Doing then Review ->
proposal with a valid diff -> patch download headers and body -> summary Completed in memory; bounce1 -> ReviewCycles 1,
Succeeded; loop -> Escalated ReviewLoopLimit (4th bounce, ReviewCycles 3), task blocked, assignee still the agent, summary
Partial; missing -> task back in Backlog assigned to the delegating human with the question in the context note; bad-edit ->
Escalated Blocked with three attempts' usage; agent -> human while running -> 409 `Tasks.AgentRunActive`, after cancel -> 200;
every P3 pre-check -> its 409 in order (C13); first assignment to the agent -> 202; member without access -> 404 on every new or
changed operation; memory hash reaches the stub (C25); Worker restart during slow (`docker compose restart worker`) -> resumed
(Attempt 2) from NextStage and finishes. UI spec: hand over through dialog 05, watch the chips progress, open the proposal and
diff, download the patch, see the summary in Task memory, cancel a slow run and reassign back to a human, the agent card chip on
the board; screenshots 1440x900 (dialog 05 agent step, run panel running, proposal with diff, memory section, board with an agent
card) to `docs/orchestration/agent-pipeline/screens/`.

## Requests from WS4 (yours)

- Cover the pure web helpers in `web/e2e/logic.spec.ts`: `parseUnifiedDiff`, `stageChipLabel` / `describePipelineStages`,
  `patchFileName`, the activity copy of AgentStageCompleted, AgentHandover, SummaryAdded and `followUp`.
- Update `web/e2e/smoke.spec.ts` (~line 79): Reassign is now enabled on an idle agent-assigned task.
- Update the ActivityTypes logic test (15 -> 19 types).

## Required

The new specs green; the WHOLE suite green on the e2e stack (report passed / skipped / failed counts); flaky results rerun once and
reported as such. A defect you find in product code: do not fix it, report it with the failing test and evidence (the lead fixes).
