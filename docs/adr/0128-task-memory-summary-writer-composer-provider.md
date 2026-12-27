# ADR 0128 - Task memory: summary writer, composer and memory provider

- Status: Accepted (amended by [0163](0163-architect-tester-routing-and-static-validation.md): design and validation lines in a Full run summary)
- Date: 2026-12-04
- Implements: P4, P9, C14, C15, C17 of tasks 3.7 + 3.8
- Relates to: [0117](0117-prompt-builder-sections-and-budgets.md), [0125](0125-task-memory-domain-and-summaries.md),
  [0127](0127-agent-handover-service.md)

## Context

ADR 0125 gave the task its memory records (summaries linked to runs, reassignments with instruction and note). Something must
write a summary when a pipeline run ends, and something must turn the records into a prompt section the next run (and the
analyst) reads, within a budget and without letting user or model text act as instructions.

## Decision

- **Writer.** `AddRunSummaryOnPipelineRunFinished` (in-process, `AgentRunStatusChanged` into a terminal status, Pipeline only)
  adds one summary per run in the same `SaveChanges` as the terminal transition, author the agent, `RunId` set. Idempotent: a
  summary with that run id already present is a no-op. The hand-over it describes is the last reassignment to the agent at or
  before the run was queued.
- **Composer.** `TaskSummaryComposer` is pure and deterministic (no LLM call): a headline (`Pipeline run completed: proposal
  changes N files, review passed after N review loops.` / `escalated (Kind) after N stages.` / `cancelled after N stages.` /
  `failed after N stages: reason`) and a body of fixed labels (Outcome, Run status, Instruction, Plan, Files, Review, Review loops,
  Escalation, Missing context, Failure, Tokens, Model, Base commit, Branch), plain text, at most 4000 characters. Outcome: Succeeded
  -> Completed; Escalated or Cancelled with at least one stage -> Partial; otherwise Failed. Stage outputs are read tolerantly (an
  unreadable output still composes). Model text is flattened to one line, stripped of control characters and Markdown emphasis,
  and capped per field.
- **Provider.** `TaskMemoryProvider.Build(task, budget)` returns the `memory` section (`IsUntrusted`, shrink order 3) or null
  when the task has no reassignment and no summary. Content newest first: the latest hand-over to the agent in full (never
  dropped), the newest 3 summaries in full, older summaries as one-line headlines, earlier reassignments as one-liners. Over
  budget, the oldest droppable block goes first; the hand-over alone is cut with the builder's truncation marker. The budget is
  measured on the escaped text. `BudgetFor(callBudget)` = `floor(callBudget * Agents__Memory__Share)` (0.15).
- People appear by kind ("a human", "the agent"), never by name or id: the model needs who is human, not who, and names are
  personal data that need not reach a provider.
- **Analyst hook.** `AnalystRunHandler` appends the section when it is not null; with no history the 3.6 prompt and its golden
  are unchanged. The pipeline handler (WS2) uses the same port.
- **Activity** (C14): `SummaryAdded` (`{summaryId, outcome, authorKind, runId?}`, actor the author, never the body),
  `AgentStageCompleted` (per stage, tokens and model in the columns, no cost) and `AgentHandover` (one entry for a human -> agent
  hand-over, source the Pipeline `AgentRunQueued`).

## Consequences

- The memory has one source, the task aggregate; no extra table or query.
- Registration: `AddTaskMemory()` (singleton, with the configured `AgentRuntimeOptions.MemoryShare`) and
  `AddAgentChoreography()` from `AddDomain`.
- Alternatives rejected: an LLM-written summary (non-deterministic, costs tokens, can leak prompt text); names in the memory
  (personal data to the provider); dropping the hand-over first (it is the instruction the run executes).
