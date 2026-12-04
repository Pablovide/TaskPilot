# Review 2 - Second (last) review cycle of task 3.6 (agent: Claude Code, READ-ONLY on product code)

Cycle 2 of at most 2. Scope: the review 1 fixes only, i.e. the diff `d014cda..5ac1c7e` of `feat/analyst-agent` (fix commits 76aee3e,
ea7693b), read against `review1.md`, `review1-fix-brief.md` and `review1-fix-report.md`. You change NO product file: you write
`docs/orchestration/analyst-agent/review2.md` (probe scripts stay OUTSIDE the repo).

The stack (project `taskpilot`) runs from the lead's checkout `E:/Projects/UNIVERSITY/TaskPilot` at 5ac1c7e with
`docker-compose.e2e.yml` (llm-stub, fast sweep), no profile `ai`; web http://localhost:3000, Api http://localhost:8080; admin and demo
credentials in that checkout's `.env` (`Admin__Email`, `Admin__Password`, `Seed__DemoPassword`). The lead already ran
`api-analyst.spec.ts` + `analyst-ui.spec.ts` on it: 20 passed, 1 skipped. You may create test data through the API and restart the
worker once; do not `down`, rebuild or change other services.

## Check

1. Each of R1-01..R1-15: fixed as the brief decided (or accepted/deferred as recorded), with a test, and holding live where it can be
   probed (R1-01 comment during `[stub:slow]` -> attempt 1, one call's tokens; R1-02 block during the call -> Succeeded, Ready,
   one promotion-failure entry; R1-03 archive during the call; R1-11 log line; R1-13 no Reply on question comments).
2. Regressions the fixes could introduce: the `IAgentRunEffects` seam (is the re-apply loop bounded, idempotent on a retry, safe
   against duplicated comments or rounds? does cancellation still discard everything? does a crash between the side-scope usage
   commit and the terminal commit leave a consistent run?), the detached-update guards (any API path that used to update a
   detached aggregate now throwing 500?), version bookkeeping between the side scopes and the main unit of work, genericity for 3.8
   (a pipeline handler with several calls and staged stages).
3. Docs vs code for the changed behaviour (ADR 0115/0116/0119/0121 amendments, analyst.md failure table, activity.md, messaging.md,
   agent-run.md, ai-layer.md).

## Output

`review2.md`: summary line (counts by severity), findings R2-NN with evidence and a concrete fix, the per-finding verdict table for
R1-01..R1-15, the probe log. Commit it (caveman-commit skill, no attribution, no Co-Authored-By), then `worker_done`.

## Autonomy

Pablo is NOT available: never ask, never use Orca `ask`, never prompt; decide and record. Never push, never force, never rewrite
history, never commit secrets, never add packages. If a check cannot be done, write NOT RUN with the reason and continue. Finish in
one turn: never end a turn without `worker_done`.
