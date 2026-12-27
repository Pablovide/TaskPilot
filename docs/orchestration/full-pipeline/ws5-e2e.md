# WS5 - E2E, CI, screenshots (agent: Claude Code)

Read `docs/orchestration/full-pipeline/shared-rules.md` and `contract.md` first; both are part of this brief. Then the reports of WS0, WS1, WS3 and WS4, and
`docs/orchestration/done-sync-unassign/lead-notes.md` (how to start the stack and run the suite in groups).

## You OWN

- `web/e2e/**` except `logic.spec.ts` and the stubs (a stub defect: fix it and say so), `.github/workflows/ci.yml`,
  `docs/orchestration/full-pipeline/screens/**`, `ws5-report.md`. A product defect: report it with evidence, do not fix it in `src/`.

## Work

1. `api-pipeline-full.spec.ts` and `pipeline-full-ui.spec.ts`, skipped unless `E2E_PIPELINE_FULL=1` (F8): the four scenarios with stage order, counters,
   escalation kind and task state; a Worker restart in the middle of a Full run; five chips and no horizontal page scroll at 1280; design notes
   and static line in the proposal; `git apply --check` of the downloaded patch as in the Minimal spec; retry after TestLoopLimit.
2. A1 (C1): its API E2E exists in `api-done-sync-unassign.spec.ts` (both entries, coalesced, none on the escalation). Check that it covers F8; add
   only what is missing. Take the timeline screenshot with both lines.
3. `pipeline-live.spec.ts`: profile and the five stages from the observed run in its JSON. Do not run it.
4. CI: in the e2e job, after the suite, recreate api and worker with the override and run the two Full specs, if that adds less than
   about 5 minutes; measure it locally.
5. Screenshots 1440x900 (and the panel at 1280): the list at the end of F8.
6. The whole suite on Minimal first, then the Full specs with the override. Leave the stack up on Minimal.

Everything a test creates it also cleans up, as the existing specs do. No fixed sleeps where a poll works. Say what failed first and why.
