# ADR 0121 - Analyst refinement UI: run polling, availability, board chip

- Status: Accepted
- Date: 2026-12-03
- Implements: R11, C4, C5, C14-C17 of task 3.6 (`docs/orchestration/analyst-agent/contract.md`)
- Relates to: [0113](0113-agent-run-lifecycle-additions.md), [0114](0114-refinement-round-rationale-and-answers.md),
  [0088](0088-activity-data-schema-v1.md) (activity data), [0082](0082-board-drag-and-drop-with-dnd-kit.md) (board card)

## Context

The analyst is asynchronous: QueueAnalystRun answers 202 and the run is polled. The task page has to show whether the analyst can
be asked (without the admin-only provider read), the live run, the rounds with their questions and answers, and refresh
everything the run changed when it ends. The board has to show which cards are being analysed without fetching one run per card.

## Decision

- **One section, one run.** `RefinementSection` (task detail, under the description, as the Figma 2:257 "agentRun" block) shows
  one run: the server's `analyst.activeRunId` (C14), else the run this page just queued (or the re-evaluation run returned by
  AnswerRefinementQuestion, C15), else the newest Analyst run of `ListTaskAgentRuns` (its outcome and C4 reason). Other
  statuses show the rounds read-only and nothing at all when there are none.
- **Polling.** `useAgentRun` uses TanStack `refetchInterval`: 2000 ms while Queued or Running (a pending cancellation included,
  C5), `false` on a terminal status or a final 4xx; TanStack stops it on unmount. A run observed going from active to terminal
  invalidates the task (prefix key `["task", id]`: detail, comments, activity, attachments, rounds, runs) and the board.
  Rounds and runs live under `["task", id, ...]` so every existing task write refreshes them too.
- **Availability.** "Ask analyst" is enabled only when `analyst.canQueue` is true and no run is active; otherwise it keeps focus
  with `aria-disabled` and `aria-describedby` pointing at a short sentence per `AnalystQueueBlocker` code (unknown future codes
  get a generic sentence). A 409 on queue refetches the rounds (stale availability).
- **Answers.** One inline answer box per unanswered question of the Open round; after the last answer the note says "The analyst
  is re-evaluating." or the blocker sentence of `reevaluationNotQueuedReason`. Focus moves to the next unanswered box, else to the
  note. A Ready round on a task still in Backlog offers ConfirmRefinementScore (score picker) and PromoteTask.
- **Timeline.** `lib/activity.ts` reads the C16 data of AgentRunQueued / Started / Finished / RefinementEvaluated; rows without
  those fields keep the 3.4 sentences. AgentRunFinished's `data.tokens` is the chip fallback when `tokenUsage` is null. Cost
  keeps the existing rule: 0 (Ollama) reads "local", a priced call "$0.0123".
- **Board.** The chip ("Analysing…" / "Queued", TaskCard status tag in agent tone, Figma 15:293) reads a board-card field
  `activeRun { id, kind, status } | null` that the contract does not have yet: requested from the lead. Until it exists no chip
  is drawn. The board refetches after a run ends through the invalidation above.

## Alternatives rejected

- Polling `GetAgentRun` (or `ListTaskAgentRuns`) per board card: N requests every 2 s for a board of any size.
- Deriving availability client-side from the task status and rounds: duplicates the C11 order and cannot see the provider config.
- "$0.00" for Ollama: reads as a priced call; hiding it loses the information that the run was local.
- Server push (SSE / SignalR): out of scope until 4.2.

## Consequences

- The board chip appears only once the lead adds `activeRun` to `TaskCard` (tasks.yaml + Api projection).
- A run finished while the page was closed is shown from `ListTaskAgentRuns`, without a refresh trigger; its effects are already
  in the freshly loaded task.
