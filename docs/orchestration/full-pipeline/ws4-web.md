# WS4 - Web (agent: Claude Code)

Read `docs/orchestration/full-pipeline/shared-rules.md` and `contract.md` first; both are part of this brief. Then `ws0-report.md` (the DTO fields), `docs/ui-design-system.md`,
`docs/design/components.md`, ADR 0078. No ADR.

## You OWN

- `web/src/**` except `globals.css`; `web/e2e/logic.spec.ts`; `docs/design/components.md`; `ws4-report.md`.
  Not the other specs, the stubs or `web/e2e/support.ts` (WS5, WS3).

## Work

1. F7 in full: chips by `profile`, board chip labels, `Test n/3`, stage details, proposal blocks, escalation text and retry for TestLoopLimit.
2. A chip shows the state of the current loop. After a tester bounce the tester reads "bounced" and the reviewer is pending, not done; after a
   design bounce the reviewer reads "bounced" and the architect runs. Derive it from the order of the recorded stages: a stage's last
   result counts as done only if no earlier stage of the sequence was recorded after it or is next. For a Minimal run the output of
   `describePipelineStages` must stay exactly as it is: keep every existing assertion.
3. The tester's text in the stage detail carries a fixed "Static validation, no test was executed" label (C6). In the proposal show the first
   line of `testSummary` as it comes from the API, clearly visible.
4. Timeline: check the sentences of `AgentStageCompleted` for Architect and Tester, and of a finished run with test loops.
5. The A1 timeline texts already exist: leave them.
6. Check the five chips at 1280 and 1440 with a mocked run in a throwaway page or Playwright script against `next dev` or `next start` (no compose
   stack); delete the script. Report the measured `scrollWidth` and `clientWidth` of the document.

## Tests (in `logic.spec.ts`, named)

Chips for Full, Minimal, null and unknown profile; Full: first run through, design bounce, other bounce, tester bounce, tester bounce then
review running, TestLoopLimit, StageLimit, succeeded, queued; `testLabel` bounds; board labels Designing and Testing; every existing
Minimal case unchanged; timeline sentences of point 4. Run `npx playwright test e2e/logic.spec.ts` (it needs no stack beyond what its global
setup asks for; if the setup needs the stack, say so and run the pure functions another way).
