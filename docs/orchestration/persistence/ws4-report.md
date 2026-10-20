# WS4 report - Agents persistence

## Summary

EF mapping and repositories for the Agents module (6 tables, 3 aggregate roots) are done on `feat/persistence-ws4`. The
scratch check validates the model, the generated DDL matches `docs/db/schema.md`, and every repository query translates.

## Files

- `Persistence/Configurations/Agents/AiProviderConfigConfiguration.cs` - `agents.AiProviderConfigs`, singleton CHECK built from `AiProviderConfigId.Instance`.
- `Persistence/Configurations/Agents/RefinementRoundConfiguration.cs` - `RefinementRounds`, unique `(TaskItemId, RoundNumber)`, questions cascade.
- `Persistence/Configurations/Agents/RefinementQuestionConfiguration.cs` - `RefinementQuestions`, two NO ACTION FKs to `tasks.Comments` without navigations.
- `Persistence/Configurations/Agents/AgentRunConfiguration.cs` - `AgentRuns`, `TokenUsage`/`RunLimits` complex types, stages and proposal cascade.
- `Persistence/Configurations/Agents/StageExecutionConfiguration.cs` - `StageExecutions`.
- `Persistence/Configurations/Agents/ChangeProposalConfiguration.cs` - `ChangeProposals`, unique `AgentRunId`.
- `Persistence/Repositories/Agents/AiProviderConfigRepository.cs`, `RefinementRoundRepository.cs`, `AgentRunRepository.cs` - port implementations.
- `Persistence/Repositories/Agents/AgentsRepositoryRegistration.cs` - scoped registrations.
- Three domain ports (see Domain changes).
- `docs/orchestration/persistence/ws4-report.md` - this report.

## Tables/queries implemented

Tables: `AiProviderConfigs`, `RefinementRounds`, `RefinementQuestions`, `AgentRuns`, `StageExecutions`, `ChangeProposals`.

Queries: `GetAsync` (single row), `GetByIdAsync` x2 (Include + split query for runs), `CountByTaskAsync`, `GetByTaskAsync` (rounds
by `RoundNumber`; runs newest first by `QueuedAt`), `GetLatestOpenByTaskAsync`, `GetActiveByTaskAsync` (Queued or Running, with children).
Add/Update/Remove as listed in the brief (config: no Remove).

## Verification

- `dotnet build TaskPilot.slnx -c Release` - 0 warnings, 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes` - clean.
- `dotnet test TaskPilot.slnx -c Release` - 790 passed, 0 failed.
- Scratch console project outside the repo (SqlServer 10.0.13, stubs for `User`, `TaskItem`, `Comment` mapping only `Id`): the model
  validates, the generated DDL for the 6 tables matches schema.md (columns, types, lengths, FKs and delete behaviours, unique and
  plain indexes, all CHECKs including `Findings BETWEEN 0 AND 7` and the singleton Id check). The scratch holds copies of the
  repository files (context type swapped); `ToQueryString()` was run on equivalent queries for the id, active, latest-open,
  by-task and config reads and all translate. The repositories themselves are internal and were not executed against a database.

## Domain changes

- `IAiProviderConfigRepository.UpdateAsync` - brief: save is Add + tracked Update.
- `IRefinementRoundRepository.UpdateAsync`, `RemoveAsync`, `GetLatestOpenByTaskAsync` - per the brief's table.
- `IAgentRunRepository.UpdateAsync`, `RemoveAsync`, `GetByTaskAsync` - per the brief's table.

## DECISION items

- `AiProviderConfig` "Get + Save only": modelled as the existing `GetAsync`/`AddAsync` plus the new `UpdateAsync`; no Remove.
- `UpdateAsync` (all three repositories): a tracked aggregate is left to change detection (new children get INSERTed because keys are
  client-assigned and not store-generated); only a detached instance goes through `DbSet.Update`, which marks the whole graph Modified.
  Callers must load via `GetByIdAsync` before mutating.
- Child shadow FK properties (`RefinementRoundId`, `AgentRunId`) are declared with an explicit type in the child configuration so
  indexes can refer to them independent of configuration order.
- `GetByTaskAsync` of rounds includes questions and is `AsNoTracking`; `GetByTaskAsync` of runs includes stages and proposal (split query), `AsNoTracking`.
  `GetActiveByTaskAsync` is tracked and ordered by `QueuedAt` ascending.
- `ChangeProposal` long text columns use an explicit `nvarchar(max)` column type for clarity.
- Observed in the lead's conventions (not changed): the shadow `Version` rowversion is generated `NULL`able in DDL.

## Requests for changes outside owned files

None.
