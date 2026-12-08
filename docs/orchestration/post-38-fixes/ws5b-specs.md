# WS5b - E2E specs and screenshots (agent: Claude Code)

Read `docs/orchestration/post-38-fixes/shared-rules.md` first (part of this brief), then `contract.md` (all of it: you test
F1-F8) and the reports `ws0-report.md` ... `ws5a-report.md` on your base (they name the aria names, test ids, helpers and stub
scenarios you use). Work in the worktree Orca gave you, branched from the integrated `feat/post-38-fixes`. The lead runs the stack
from that same commit with the e2e override (`docker compose -f docker-compose.yml -f docker-compose.e2e.yml --profile ai up -d
--build`); never stop, rebuild or `down -v` it; if you must rebuild because a fix of yours needs it, rebuild only the service you
changed (`up -d --build <service>`) and say so. ADR: none (0144 belongs to WS5a).

## You OWN (exclusive)

`web/e2e/**` except `web/e2e/fixtures/llm-stub/**`; `docs/orchestration/post-38-fixes/screens/**`;
`docs/orchestration/post-38-fixes/ws5b-report.md`. Defects you find in product code: do not fix them; describe each (spec,
steps, observed, expected) under "Defects found" in the report and mark the spec `test.fixme` with the defect id, so the lead
fixes and un-fixmes them.

## Specs to add or update (named)

logic.spec.ts: `transitions mirror C2 table` (every pair), `Done drags to ToDo and Backlog only`, `section defaults per F1`,
`retryDisabledReason cases`, `analystRetryDisabledReason cases` (helpers named in ws4-report.md).
api-attachments-links.spec.ts: `RemoveAttachment 204 then 404`, `RemoveAttachment needs If-Match (428) and fresh version (412)`,
`RemoveAttachment records AttachmentRemoved activity`.
api-kanban.spec.ts: `every new move pair succeeds` (Doing/Review/Done -> ToDo, Done -> Backlog), `Done reopen clears resolvedAt`,
`Backlog to ToDo without score keeps existing score`, `move refused with AgentRunActive while a run is active`,
`blocked task can move back to ToDo and Backlog`.
api-analyst.spec.ts: `F6 regression: late analyst run after task left Backlog creates no round` (`[stub:analyst-late]`),
`F6 regression: promoted task moved to Doing and handed over has exactly the analyst rounds it had`, `analyst retry after Ready
queues a retry run`, `analyst retry supersedes an open round`, `analyst retry beyond MaxManualRounds is 409`.
api-pipeline.spec.ts: `pipeline retry after escalation clears agent-set block and passes` (`[stub:pipeline-retry-pass]`),
`pipeline retry refused with human-set block`, `pipeline retry refused for a non-latest run`, `retry instruction is in task memory`,
`failed run exposes failureDetail` (bad-edit), `whole-file edit passes` (`[stub:pipeline-whole-file]`),
`assign to agent without context note`, `human reassign without context note`.
UI (board.spec.ts, task-detail-edit.spec.ts, agent-handover-ui.spec.ts, task-attachments-links.spec.ts, analyst-ui.spec.ts):
`collapsible sections toggle with keyboard and aria-expanded`, `collapsed state persists after reload`, `comment deep link
expands Comments`, `remove attachment with confirmation`, `drag Done card to ToDo`, `drag Doing card to Backlog`, `retry button
on escalated run with instruction`, `run analyst again button`, `assignee picker has no AI Agent option`, `reassign dialog and
hand-over dialog have no context note textbox`.
Update every existing assertion these changes alter (the disabled AI Agent option, the context note field, Done not draggable,
ActivityTypes count 21, attachments in the side panel) and list each one with the reason.
screens.spec.ts: 1440x900 screenshots to `docs/orchestration/post-38-fixes/screens/`: `task-detail-expanded.png`,
`task-detail-collapsed.png`, `agent-run-retry.png` (terminal run with Retry), `refinement-run-again.png`,
`board-done-dragged-back.png`.
pipeline-live.spec.ts (opt-in `E2E_PIPELINE_LIVE=1`): add the F8 samples S/M/L on `octocat/Spoon-Knife` (C17), each recording run
status, stages, attempts, tokens, latency into the test output (G6 data; not a gate).

## Extra commands

`npx playwright test` with the stack above: whole suite green (live specs skipped without their env var); `npm run lint`,
`npm run typecheck`. Report pass/skip/fail counts.
