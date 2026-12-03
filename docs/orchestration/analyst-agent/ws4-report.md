# WS4 report - Web: refinement section, run state, agent comments, timeline lines, board chip (task 3.6, Claude Code)

## Summary

Built the analyst UI against the WS0 contract: API hooks for the eight agents operations plus PromoteTask, a `RefinementSection`
on the task detail page (C14 availability with a reason per blocker, run state with PipelineStage, 2 s polling with
invalidation when the run ends, cancel and "Cancelling…", open-round checklist with inline answer boxes, the C15 re-evaluation
note, Ready-in-Backlog score confirmation + promotion, closed rounds collapsed), refinement tags on agent question comments,
richer timeline lines for the four agent activity types with the token chip, and the board "Analysing…" chip driven by a
requested board-card field. Pure logic is unit-tested under the Playwright runner (no page); the section was exercised against
mocked API responses in a real browser. No backend, contract, globals.css or package change.

## Files

- `web/src/lib/api/types.ts`: agents types (AgentRun, RefinementRound, RefinementQuestion, AnalystAvailability,
  AnalystQueueBlocker, RefinementRoundList, RefinementAnswerResult, RunLimits, EscalationKind, PromoteTaskRequest),
  `ActivityType` + `AgentRunQueued`, optional `TaskCard.activeRun` (requested field).
- `web/src/lib/api/agents.ts` (new): fetchers and hooks: `useRefinementRounds`, `useTaskAgentRuns`, `useAgentRun` (polling),
  `useQueueAnalystRun`, `useCancelAgentRun`, `useAnswerRefinementQuestion`, `useConfirmRefinementScore`, `invalidateAfterRun`,
  `agentKeys`, plus plain `getRefinementRound` / `listTaskAgentRuns` etc.
- `web/src/lib/api/analyst.ts` (new): pure helpers (`runPollInterval`, `isRunActive`, `describeBlocker`, `describeRun`,
  `formatElapsed`, `formatTokens`, `OUTCOME_LABEL`).
- `web/src/lib/api/client.ts` (`promoteTask`), `web/src/lib/api/taskMutations.ts` (`usePromoteTask`).
- `web/src/lib/activity.ts`: AgentRunQueued / Started / Finished / RefinementEvaluated sentences from C16 data, `formatDuration`,
  `ActivityView.tokens`.
- `web/src/components/task/RefinementSection.tsx` (new), `ActivityTimeline.tsx` (token fallback), `CommentsSection.tsx`
  (refinement tags).
- `web/src/components/board/model.ts` (`activeRunChip`, used by `cardView`).
- `web/src/app/(app)/projects/[projectId]/tasks/[taskId]/page.tsx` (mounts the section under the description).
- `web/e2e/analyst-logic.spec.ts` (new, unit tests).
- `docs/design/components.md` (3 rows), `docs/adr/0121-analyst-refinement-ui.md` (new, Accepted), this report.

## Decisions implemented (R/C ids)

- R11 refinement section on Backlog tasks; read-only history on other statuses (hidden when there are no rounds).
- C14 "Ask analyst" disabled from `RefinementRoundList.analyst` with one human sentence per `AnalystQueueBlocker` code.
- R11 / C4 / C5 run state: PipelineStage Queued / "Analysing · elapsed" / "Cancelling…" (Running with
  `cancellationRequestedAt`) / Finished / "Failed: <reason>" / "Escalated: <reason>" / Cancelled; header with tokens, budget,
  attempt, model; "Cancel run" while active.
- R11 polling every 2 s (`refetchInterval` false on terminal or final 4xx; stops on unmount); on active -> terminal:
  invalidate task, comments, activity, attachments, rounds, runs (prefix `["task", id]`) and the board.
- R11 / C15 open round checklist (ticked + answer text from the linked comment), inline answer box per unanswered question,
  "The analyst is re-evaluating." or "not asked again: <reason>" note; the re-evaluation run is cached and polled at once.
- R11 Ready round on a Backlog task: score picker -> ConfirmRefinementScore; "Promote to ToDo" -> PromoteTask (If-Match).
- R11 / C7 proposed score, rationale, evaluation rationale; closed rounds in `<details>` with outcome and score.
- R11 / C17 agent comments render with the Comment agent variant (already the case: violet, sparkle, "AI", never editable);
  question / answer comments get "Refinement round n · question i/m" / "· answer i/m" tags (Figma 2:257).
- C16 timeline lines for AgentRunQueued / Started / Finished / RefinementEvaluated; model · tokens · cost chip.
- R11 board chip "Analysing…" / "Queued" from `TaskCard.activeRun` (requested); board refetch after the run ends.
- 2.7 D7: sr-only `role="status"` live region (state changes only), labelled answer boxes, focus after submit (next box, else
  the note), `aria-disabled` + `aria-describedby` on "Ask analyst" and "Promote to ToDo", native keyboard order.

## Tests added

`web/e2e/analyst-logic.spec.ts` (pure modules under the Playwright runner, no page, like `logic.spec.ts`):

- analyst run polling: "polls every 2 s while Queued or Running and stops on every terminal status"
- analyst blocker sentences (C14 / C15): "every pre-check code has its own short sentence, never the raw code"; "no code means no
  reason; an unknown code gets the generic sentence"
- analyst run state (PipelineStage view): "Queued -> pending 'Queued', active"; "Running -> 'Analysing' with the elapsed time since
  start"; "Running with a cancellation request -> 'Cancelling…', still active"; "terminal outcomes carry the C4 reason";
  "formatElapsed and formatTokens"
- timeline lines for the agent activity types (C16): "AgentRunQueued"; "AgentRunStarted"; "AgentRunFinished: status, escalation
  kind, duration and sanitized reason; tokens exposed for the chip"; "RefinementEvaluated: round, outcome, score and question
  count"; "the chip shows model, tokens and cost (0 = local, the Ollama DECISION)"; "formatDuration"
- board card chip for an active run: "Running analyst -> 'Analysing…' in agent tone; Queued -> 'Queued'"; "no field, null or a
  terminal run -> no chip (nothing is fetched per card)"; "Blocked wins over the run chip"

## Verification

| Command | Result |
|---|---|
| `npm ci` (web, lockfile unchanged) | ok |
| `npm run lint` | 0 problems |
| `npm run typecheck` | ok |
| `npm run build` | ok (all routes built) |
| Raw-colour / arbitrary-value grep (`#hex`, `rgb(`, `hsl(`, `oklch(`, `-[...]`) over every touched web file | 0 hits |
| Unit specs: `logic.spec.ts` + `analyst-logic.spec.ts` with a temporary config without `globalSetup` (the default config logs in against a running stack) | 124 passed |
| Mocked-API browser check (`next start` + Playwright route interception, scratch script, not committed): open round with one answered question, answer the last one; queue from empty; running run polled then cancelled; Ready round on a blocked Backlog task | "Ask analyst" `aria-disabled` + `aria-describedby`; answer posted, focus moved to the "not asked again" note; GetAgentRun polled 5 times in ~7 s while Running, "Cancel run" -> "Cancelling…" and the live region said "Cancelling the analyst run."; Failed run showed "Failed: Task is blocked."; score picker + Confirm + Promote (disabled "Unblock the task first."); no page errors |
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1807/1807; Api.Tests 745 passed, 14 skipped (live), 0 failed |
| Full Playwright suite with / without profile `ai` | NOT RUN: needs the compose stack and the WS1-WS3 backend (still in progress in parallel); the E2E is WS5's |
| Figma MCP | RUN: `get_design_context` 2:257 (agentRun block, analyst comment header); 15:293 and 8:292 read from `docs/design/figma/*.png` (board "Analyzing…" / "Queued" tags) |

## DECISION items

- Pure helpers live in `lib/api/analyst.ts` (owned path) rather than `lib/analyst.ts`. Rejected: a new top-level lib file outside
  the owned paths.
- Unit tests in a new `e2e/analyst-logic.spec.ts` under the Playwright runner (the only runner; no package may be added).
  Rejected: editing `logic.spec.ts` (shared) or WS5's spec files.
- The section shows ONE run: `analyst.activeRunId`, else the run this page queued / the re-evaluation run, else the newest Analyst
  run (its outcome). Rejected: a run history list (not in R11).
- `ListTaskAgentRuns` reads one page of 20 (newest first). Rejected: walking every cursor.
- While a run is active, "Ask analyst" shows the run-active sentence even if the cached availability lags.
- Disabled actions use `aria-disabled` (focusable, with the reason) instead of `disabled`.
- Unknown blocker codes read "The analyst cannot be asked right now." instead of the raw code.
- Cost chip keeps the existing rule (0 -> "local", positive -> "$0.0123"). Rejected: "$0.00" (reads as priced) and hiding it.
- AgentRunFinished sentence: "reported the analyst run <status>[ (<escalation>)][ after <duration>][: <reason>]"; entries without
  C16 fields keep the 3.4 sentences (the existing `logic.spec.ts` cases stay green).
- Board chip on the TaskCard status tag (agent tone): "Analysing…" (Running analyst), "Queued" (Figma 15:293); Blocked wins; the
  card variant is unchanged. British spelling per the brief (Figma says "Analyzing…").
- Board chip source: an optional `TaskCard.activeRun { id, kind, status } | null` typed client-side but NOT in the contract; no chip
  until the server sends it. Rejected: per-card GetAgentRun (N+1 polling).
- `useNow` ticks once per second only while Running; the live region never contains the elapsed time.
- The PromoteTask hook reuses `useTaskWrite` (If-Match from the task ETag; 412 refetch).

## Requests for changes outside owned files

- **Lead (contract `docs/api/modules/tasks.yaml` `TaskCard`, Api board projection, bundle + fixture):** add
  `activeRun: { id: Id, kind: AgentRunKind, status: AgentRunStatus } | null` (required, nullable): the Queued or Running run of the
  task (at most one, ADR 0044). The web already reads it; the board chip appears as soon as it is served. Optionally an
  `openQuestionCount` for the Figma "3 questions" tag on Backlog cards (not implemented).
- **WS5 (E2E):** selectors available: section `aria-labelledby="refinement-heading"` (heading "Refinement"), buttons "Ask analyst",
  "Cancel run", "Send answer", "Confirm score", "Promote to ToDo", answer boxes labelled "Answer to question n", the run Badge text
  (Queued / Running / Succeeded / Failed / Escalated / Cancelled / Cancelling), PipelineStage caption "Analysing · …", the note
  "The analyst is re-evaluating.", closed rounds "Round n · <outcome> · score s". The four screenshots of R12 can target the section.
- **Lead (`docs/adr/README.md`):** index row for 0121 (Accepted).
