# WS2 report - AgentRun state machine

## Summary
D3 a-e implemented in the AgentRun aggregate; final machine documented with diagrams and 5 ADRs. Build 0 warnings, format clean,
808 tests pass (baseline 790).

## Files
- Domain: `Agents/Runs/{AgentRun,AgentRunStatusChanged,RunLimits}.cs`, new `Agents/Runs/EscalationKind.cs`.
- Infrastructure: `Persistence/Configurations/Agents/AgentRunConfiguration.cs`.
- Tests: `Agents/Runs/{AgentRunLifecycle,AgentRunPipeline,AgentRunStatusEvent,AgentRunToken,RunLimits}Tests.cs`, new `AgentRunRecoveryTests.cs`.
- Docs: `docs/db/schema.md` (AgentRuns row + ER), `docs/architecture/state-machines/agent-run.md`, `docs/adr/0010..0014-*.md`, this report.

## Decisions implemented
- D3a: `EscalationKind` enum, `AgentRun.EscalationKind`, `Escalate(kind, reason, now)`, event carries `EscalationKind?` (trailing optional param). Blocked/ReviewLoopLimit/TestLoopLimit/StageLimit/TokenBudget assigned inside the aggregate.
- D3b: `AddUsage`/`RecordStage` over budget escalate with TokenBudget and still return `Failure(TokenBudgetExceeded)`.
- D3c: `Attempt`, `RunLimits.MaxAttempts` (default 3), `Interrupt(now)`; stages kept, resume at `NextStage`.
- D3d: cooperative cancel documented (ADR 0013, agent-run.md).
- D3e: final machine documented and tested (ADR 0014).

## Tests added
New `AgentRunRecoveryTests` (12), escalation-kind asserts for every kind, token-budget escalation tests, MaxAttempts limit tests, illegal Interrupt/Escalate from terminal states. 790 -> 808.

## Verification (from src/)
- `dotnet build TaskPilot.slnx -c Release`: 0 warnings, 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes`: pass.
- `dotnet test TaskPilot.slnx -c Release`: 808 passed.

## DECISION items
- `AddUsage` gained a `DateTimeOffset now` parameter (needed for the escalation event). No callers outside tests.
- `RunLimits.MaxAttempts` is persisted as a new column `LimitsMaxAttempts` (complex-property style like the other limits); the brief listed only Attempt and EscalationKind.
- `Interrupt` clears `StartedAt`; failure reason text "The run was interrupted N times.".
- Over-budget `RecordStage` is checked after structural validation, so wrong-stage errors never escalate.
- `Escalate` throws `ArgumentOutOfRangeException` for an undefined kind (same style as other enum guards).
- Escalated is not resumable; retry means a new run (ADR 0014).

## Requests for changes outside owned files
- Lead: EF migration adding `Attempt int NOT NULL DEFAULT 0`, `EscalationKind tinyint NULL`, `LimitsMaxAttempts int NOT NULL DEFAULT 3`, `CK_AgentRuns_Attempt`, enum CK for EscalationKind (0..5); regenerate `db/init/010-schema.sql`.
- Lead: add ADRs 0010-0014 and agent-run.md to the indexes.
- WS3/WS5: handlers should switch on `AgentRunStatusChanged.EscalationKind` (MissingContext vs others); consumer: Running at delivery => `Interrupt` then `Start`.
- No files outside ownership broke; no edits made outside owned files.
