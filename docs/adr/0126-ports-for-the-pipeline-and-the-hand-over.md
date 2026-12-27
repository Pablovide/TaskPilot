# ADR 0126 - Ports for the pipeline and the hand-over

- Status: Accepted (amended by [0164](0164-agents-deliver-to-git.md): writing has its own ports, the ones described here still only read)
- Date: 2026-12-04
- Implements: P3, P7, C7, C11, C12, C18 of tasks 3.7 + 3.8
- Relates to: [0009](0009-read-only-git-repository-access.md), [0040](0040-assignee-resource-and-agent-handover.md),
  [0115](0115-agent-runtime-abstractions.md)

## Context

The pipeline commits progress while it runs (unlike the analyst, whose effects are applied once), reads whole files at a commit,
and the hand-over spans two modules while Tasks may not reference Agents.

## Decision

- `IAgentRunStageRecorder` (`Runtime/Abstractions`): `RecordAsync(StageRecord)` and `RecordBaseAsync(baseCommit, branch)` return
  `StageRecordResult(Recorded, Status, NextStage, ReviewCycles, Escalation)`. Implemented by `AgentRunSession` (WS2): side scope,
  same gate, fresh read, same lost-run rule as the usage commit, `countUsage: false`. `AgentRunContext` gains `Stages` plus the
  convenience `RecordStageAsync<TOutput>(...)` (serializes with `LlmJson.Options`) and `RecordBaseAsync(...)`. Until WS2 the
  executor passes `NotSupportedStageRecorder` (throws; the analyst never records stages).
- `IRepositoryFileReader` (`Domain.Contracts/Agents/Llm`): `ResolveBaseAsync(project, workingBranch)` -> `RepositoryBase(Commit,
  Branch, DefaultBranch)` (working branch head when the clone has it, else the default head; `Projects.RepositoryNotSynced`) and
  `ReadAsync(project, commit, paths, maxBytesPerFile)` -> `RepositoryFileState(Path, FileStatus, Content?)` with `FileStatus {
  Present, Missing, Excluded, TooLarge, Binary, Invalid }`. Read-only LibGit2Sharp in Infrastructure (WS3), Worker only; the
  exclusion list is the context provider's.
- `IAgentAssignment` (`Domain.Impl/Tasks/Commands`): every AssignTask path that involves the agent; returns `AssignTaskResult(Task,
  AgentRun? Run)` (Run set -> 202). Implemented by `AgentHandoverService` (WS1). `AssignTaskInput` gains `Instruction`. The run is
  the aggregate because the domain has no run read model (C12 named one).
- `PipelineOptions` (C18) and `AgentRuntimeOptions.MemoryShare` (0.15, `Agents__Memory__Share`, validated in (0, 1)).

## Consequences

- No port offers a Git write; production code never runs `git` (C29).
- File content and model output stay untrusted data in prompts.
- Alternative rejected: the handler saving through the executor's unit of work (would bypass the gate and the lost-run rule).
