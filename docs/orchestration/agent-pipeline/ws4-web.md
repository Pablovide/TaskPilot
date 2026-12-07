# WS4 - Web: hand-over dialog, run panel, proposal and diff, task memory, board chip (agent: Claude Code)

Read `docs/orchestration/agent-pipeline/shared-rules.md` first: it is part of this brief. Work in the worktree Orca gave you
(branched from `feat/agent-pipeline` after WS0 was integrated: the contract in `docs/api` is final for you; code against it, the
API is implemented in parallel by WS1/WS3). ADR: 0133.

## Figma

File `FdNbFTbitQzgb2yh0j5qzQ`: 05 reassign dialog human -> AI Agent `2:445`, 04 task detail `2:257` (agent run panel, pipeline
stages, proposal, memory), board hi-fi `15:293` (agent card variant, PipelineStage chip), components `8:292` (PipelineStage,
Avatar Agent, Comment agent). Load the `figma:figma-design-to-code` skill, `create_session`, then `get_design_context` /
`get_screenshot`. If the MCP is not signed in, use the design-system docs, `docs/design/figma/*.png` and the existing screens, and
record NOT RUN. Tokens only (no raw colours, no arbitrary values); a11y as 2.7 D7 (labels, focus, keyboard, live regions).

## You OWN (exclusive)

- `web/src/components/task/**` (AssigneeControl + the reassign dialog agent step, new `AgentRunPanel`, `ProposalView`,
  `DiffViewer`, `TaskMemorySection`, `AddNoteDialog`), `web/src/components/board/**` (agent card variant, PipelineStage chip),
  `web/src/components/ui/**` only for new primitives you need (e.g. `PipelineStage` if missing), `web/src/lib/api/**` (types,
  hooks, polling, patch download), `web/src/lib/**` helpers (activity copy for the new types: AgentStageCompleted,
  AgentHandover, SummaryAdded, `followUp` "not applied: ..."), `docs/design/components.md` rows, ADR 0133,
  `docs/orchestration/agent-pipeline/ws4-report.md`.
- NOT yours: `web/e2e/**` (WS5), `globals.css @theme`, package files.

## Work (P10, C20, C21, C26, C27)

1. Dialog 05: AI Agent option enabled; agent step with instruction (required, multiline), working branch (prefilled from the
   task or `tp-<n>-<slug>`, datalist from ListProjectRepositoryBranches), context note (required; for a first assignment
   optional, defaulting server-side); inline pre-check reasons before submit (archived, provider, repository sync, status,
   blocked, active run) from data already loaded; submit -> 202 -> invalidate and the run panel appears. Agent -> human disabled
   while a run is active: "Cancel the agent run first" + a link focusing the Cancel button.
2. Run panel: Planner / Implementer / Reviewer chips (done, running, pending, blocked), "Review n/3", elapsed, tokens vs budget,
   Cancel; poll per C27; expandable stage details (plan, steps, files; implementer notes and edited paths; reviewer rationale and
   comments); escalation / failure reason text.
3. Proposal view when the run has a proposal: plan, files with kinds and +/- counts, in-house diff viewer (monospace, line numbers,
   added/removed via tokens, per-file collapse with buttons, keyboard navigable: Tab to file headers, Enter/Space toggles, arrow
   keys or j/k between files), "Download patch" (blob through the request wrapper as 3.4), copyable `git apply TP-<n>-run-<id>.diff`,
   the note "Applying the patch to the repository is done by a human".
4. Task memory section: summaries newest first (agent: violet + outcome Badge; human: avatar), hand-over history from the task's
   reassignments (who -> whom, note, instruction, branch), "Add note" -> AddTaskSummary.
5. Board: agent-assigned cards use the Agent variant; active pipeline run chip per C26.

## Required (named) checks

`npm run lint`, `npm run typecheck`, `npm run build`, the raw-colour / arbitrary-value grep (zero in touched files). If the repo
has unit tests for web lib helpers (e.g. `web/e2e/logic.spec.ts` style pure tests are WS5's), list in your report the helper
functions WS5 must cover: `diff parsing`, `stage chip label`, `patch filename`, `activity copy for the three new types`. Report
the Figma frames you used and every deviation from them.
