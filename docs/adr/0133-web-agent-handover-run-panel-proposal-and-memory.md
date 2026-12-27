# ADR 0133 - Web: agent hand-over, run panel, proposal diff and task memory

- Status: Accepted (amended by [0164](0164-agents-deliver-to-git.md): with agent push on, the UI shows the commit and the pull request, and the `git apply` steps only
  without a pushed commit)
- Date: 2026-12-04
- Implements: P10, C20, C21, C26, C27 of tasks 3.7 + 3.8 (WS4)
- Relates to: [0092](0092-web-attachments-links-timeline.md) (blob download), ADRs 0123-0126 (pipeline contract)

## Context

The pipeline contract (WS0) lets a member hand a ToDo / Doing task to the AI Agent (AssignTask 202 + AgentRun), exposes the run's
recorded stages, a change proposal with a unified diff and a patch download, and the task memory (summaries). The web needs the
hand-over dialog, a view of the running pipeline, a way to review the proposal, and the memory, without new packages and with tokens
only.

## Decision

- **Hand-over (dialog 05).** `AssigneeControl` gains a Human / AI Agent radio group; the agent step sends `AssignTask` with
  `{ assignee: { kind: "Agent" }, instruction, workingBranch, contextNote? }` through a separate client call (`handOverToAgent`)
  because the 202 body is an `AgentRun`, not a task; the run is cached and the task, runs, activity and board are refetched. The P3
  pre-checks the page can already tell are shown inline (pure `handoverBlockers`, server order) and keep the submit
  `aria-disabled`; unknown inputs are left to the server's 409. The provider check reuses the analyst availability already loaded
  (`Agents.ProviderNotConfigured`), since members cannot read the admin provider. Agent -> human is the existing human form; while a
  run is active the button is `aria-disabled` with "Cancel the agent run first." and a link that focuses the run panel's Cancel.
- **Run panel.** The latest Pipeline run of `ListTaskAgentRuns` is polled through the 3.6 `useAgentRun` (2 s `refetchInterval`,
  false on terminal or a final 4xx, stops on unmount); its active -> terminal edge invalidates the task prefix and the board once
  (C27). Summaries and the proposal are keyed under `["task", id, ...]` so that one invalidation covers them. Chips come from the
  pure `describePipelineStages` (Minimal profile: Planner, Implementer, Reviewer).
- **Proposal and diff.** The proposal is fetched only when `hasProposal` is true. The diff viewer is in-house: `parseUnifiedDiff`
  (pure, tolerant, CRLF-safe) + a `<table>` per file, file headers as disclosure buttons with arrow / j / k navigation. "Download
  patch" uses `requestBlob` (bearer, 401 refresh) like 3.4 attachments; the file name is the server's Content-Disposition, else
  `patchFileName` (C21). The page never applies a patch (ADR 0009).
- **Memory.** `TaskMemorySection` lists summaries newest first and the hand-over history (the former "Reassignment history",
  kept as a sub-section with the same name) and adds notes through `AddTaskSummary`.
- **Board.** `activeRunChip` delegates to `stageChipLabel` (C26).

## Consequences

- The task page grows two sections; the Comments / Task memory / Activity tab strip of Figma 2:257 is still not built.
- Model output (plan, notes, rationale, questions, diff) is rendered as text only, never as markup.
- Pure helpers (`parseUnifiedDiff`, `stageChipLabel`, `describePipelineStages`, `patchFileName`, `handoverBlockers`, the activity
  copy) are unit-tested by WS5 in the e2e logic specs (no unit test runner in `web/`).
- Alternatives rejected: a diff package (forbidden, and the contract diff is small); polling the board per card (N+1); putting
  the proposal in a modal (keyboard reviewers lose their place when the run refreshes).
