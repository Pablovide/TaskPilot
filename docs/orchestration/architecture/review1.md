# Cross-review 1 - feat/architecture (task 2.4)

Reviewed at HEAD `201760a` (read-only). Checked: Mermaid diagrams vs code, D1-D7 coverage, ADR statuses/format/facts, the five worker
reports, `docs/db/schema.md` + `AgentRunStateMachine` migration vs `AgentRunConfiguration`, `EfUnitOfWork` dispatch.

Verified OK (no finding): `dotnet build -c Release` 0 warnings; `dotnet test -c Release` 854 passed (790 + 18 + 33 + 3 + 10 matches the
per-WS deltas 808/823/793/800); `dotnet format --verify-no-changes` clean; `dotnet ef migrations has-pending-model-changes` reports no
drift; migration `Up`/`Down`, snapshot, `db/init/010-schema.sql` and `schema.md` row/ER agree with `AgentRunConfiguration` (Attempt int
NOT NULL DEFAULT 0 + CK >= 0, EscalationKind tinyint NULL + CK 0..5, LimitsMaxAttempts int NOT NULL DEFAULT 3); only ADR 0015 and 0021
are Proposed (README index agrees); agent-run, task-status and refinement-round diagrams use real state/method/event names; no commit
carries agent attribution.

## High

None.

## Medium

1. **medium** - `docs/architecture/messaging.md:28-33` (dispatch sequence) - Diagram order is wrong and contradicts the code. It shows
   commit first, then `IDomainEventDispatcher`, and `Events->>Broker: DispatchAsync` (an in-process handler publishing to RabbitMQ).
   `EfUnitOfWork` does dispatch -> one `SaveChanges` -> clear events, and its comment says integration messages are published by the
   *caller after* `SaveChangesAsync` returns. Fix: redraw as Caller -> UoW dispatch to handlers -> SaveChanges (aggregates + handler
   changes) -> clear events -> return -> caller `IAgentRunDispatcher.DispatchAsync`.
2. **medium** - `docs/architecture/messaging.md:79-90`, `EfUnitOfWork.cs:20-22`, `AgentRun.Queue` (`AgentRun.cs:84`) - Publish-after-commit
   has no mechanism for runs queued *inside* handlers (choreography row 7, `QueueRunOnReassignedToAgent`). The caller of `SaveChangesAsync`
   cannot see that run: `Queue` raises no event (G1 in task-status.md), events are cleared after the save, and the UoW never publishes.
   Until the sweep runs (minutes), the run is not started. Fix: record a DECISION/ADR (0029) naming who publishes handler-queued runs;
   e.g. `AgentRun.Queue` raises an `AgentRunQueued` event and an after-commit hook (or the UoW) collects those and calls
   `IAgentRunDispatcher`, or the handler registers the id with a scoped "pending dispatches" collection that the UoW flushes after save.
3. **medium** - `messaging.md:55,66-68`, `ADR 0026`, `AgentRunSweepOptions.HeartbeatTimeout`, `IAgentRunRepository.cs` - The sweep relies on a
   "heartbeat" and on repository queries ("stale Queued", "heartbeat-expired Running") that do not exist: `AgentRun` has no heartbeat
   property/column, `IAgentRunRepository` only has `GetByIdAsync/GetActiveByTaskAsync/GetByTaskAsync`, and the only index is
   `IX (TaskItemId, Status)` (ADR 0026 consequence says "indexed run timestamps/status"; status.md phase 4 mentions indexes, none were
   added). D7 is therefore only half implemented/recorded. Fix: add a DECISION (or ADR) stating the heartbeat field (e.g.
   `LastHeartbeatAt`, or reuse `StartedAt` as an upper bound), the port method (e.g. `GetStaleAsync(queuedBefore, heartbeatBefore)`) and
   the index `(Status, QueuedAt)`; or soften the docs to "planned, not designed".
4. **medium** - `src/TaskPilot.Infrastructure/Persistence/EfUnitOfWork.cs:25-45` - `dispatched` is local to the call. If `SaveChangesAsync` (or
   a later dispatch round) throws, the events stay on the aggregates (as the comment promises) but a retry on the same scoped `DbContext`
   re-dispatches every event, so handlers run twice and tracked handler-created entities (e.g. `ActivityEntry` added in the failed
   attempt) are duplicated. Fix: either clear/skip dispatched events only on success *and* document that a failed unit of work must be
   discarded (scoped context thrown away), or make handlers idempotent (ADR 0018 says so, but nothing enforces it), and add a test with
   a throwing dispatcher. Also note there is no test at all for the new dispatch loop (Infrastructure has no test project, the brief said
   none, but this is the only non-trivial logic added in phase 4); at minimum add an integration/unit test via the in-memory/Sqlite
   provider or a `DECISION` saying it is deferred to 2.7.
5. **medium** - `docs/domain/rule-coverage.md:156` - Row A-19 cites three tests that no longer exist after WS2 renamed them:
   `AddUsageFailsWhenBudgetWouldBeExceededAndLeavesStateUnchanged`, `AddUsageFailsWhenSingleUsageExceedsBudget`,
   `RecordStageFailsWhenItsUsageExceedsBudgetAndRecordsNothing` (now e.g. `AddUsageEscalatesWithTokenBudgetWhenBudgetWouldBeExceeded`,
   `AddUsageEscalatesWhenSingleUsageExceedsBudget` in `AgentRunTokenTests.cs`). The file claims "every cited test was opened". Also A-27
   (line 164, "public `Escalate(reason)`") still names the old signature and there are no rows for the new D3 rules (`Attempt`,
   `Interrupt`, `EscalationKind`, token-budget escalation, `AgentRunDeliveryDecision`, LLM ports). Fix: rename the cited tests, update
   A-27 to `Escalate(kind, reason, now)`, add rows (AgentRunRecoveryTests, AgentRunDeliveryDecisionTests, LlmContractTests).
6. **medium** - `docs/architecture/overview.md:41,49`, `:31,:93`, `docs/adr/0003-separate-worker-and-rabbitmq.md:12` - Stale after the WS5 merge: overview says
   "RabbitMQ is planned for WS5 and is not present in compose yet" and the deployment diagram draws it as `planned in WS5`; ADR 0003 says
   "RabbitMQ is not yet in docker-compose". `docker-compose.yml` now has a `rabbitmq` service (rabbitmq:4-management, ports 5672/15672,
   volume `taskpilot-rabbitmq-data`, healthcheck) and the worker `depends_on` it. Fix: list rabbitmq among the services, draw
   `Worker --> MQ`, remove the "planned" wording for the broker (the *client adapter* is still planned), fix ADR 0003. WS1 wrote these
   before WS5 existed; nobody reconciled them at integration.
7. **medium** - `docs/architecture/overview.md:37` - "Commercial vendor selection is proposed; see ADR 0009." ADR 0009 is the Git/LibGit2Sharp
   decision; the proposed vendor ADR is 0021. Fix: `see ADR 0021`.
8. **medium** - `docs/adr/0001..0009` (lines 14-21 of each) - The "Options considered" and "Consequences" sections are the same generic boilerplate in
   all nine ADRs ("Keep the decision implicit...", "Use the alternative noted in the context (separate Application layer, provider SDK
   contract, arbitrary configuration identity, or unrestricted repository access)..."). They do not name real alternatives for the
   decision (e.g. 0002: separate Application project; 0005: exceptions; 0008: per-user/per-project config; 0009: shelling out to `git`
   or write access), violating the "Options considered (with why rejected)" format. Fix: write real options/consequences per ADR (0002 at
   least must say why the TFG's four-project table was rejected).
9. **medium** - `docs/orchestration/architecture/ws1-report.md` (Verification section) - WS1 did not run build/format/test or commit ("shell
   unavailable") and admits it never checked its text against D3-D7 ("Current code has not yet been checked against every future contract
   detail"). The merge commit `b17ac01` landed anyway, and findings 6/7/8 are consequences. Not an artefact bug, but the report's
   claims about verification are "not run": confirm the lead re-ran the three commands post-merge (this review did: all green) and note it
   in status.md.

## Low

10. **low** - `docs/orchestration/architecture/status.md:17-24` - Phases 2-6 still say "waiting for worker_done / pending"; all five workstreams and the
    lead changes (migration, `EfUnitOfWork`, `NoOpDomainEventDispatcher`) are merged. Phase 4 lists "indexes", not done. Fix: update table.
11. **low** - `docs/architecture/state-machines/task-status.md:69-71`, `docs/adr/0018-domain-events-then-in-process-handlers.md:27`,
    `docs/architecture/messaging.md:86-90` - Still phrased as "request to the lead" / "design"; `EfUnitOfWork` now dispatches and
    `NoOpDomainEventDispatcher` is the default registration. Also messaging.md says handler changes are saved "within the same
    transaction" and events preserved on failure, but does not mention `MaxDispatchRounds = 10` (cycle guard) or the `NoOp` default.
    Fix: rewrite as "implemented in `EfUnitOfWork`", document the round cap and NoOp default.
12. **low** - ADR file format is inconsistent: 0001-0009 `- Status:` bullets with `# ADR NNNN - Title` (matches `docs/adr/README.md` template);
    0010-0014 `# 0010. Title` + plain `Status:`/`Date:`; 0015-0019 `# ADR 0015: Title` + `## Status` / `## Date` headings; 0020-0024 `# ADR 0020: Title` + bullets
    and compressed sections; 0025-0029 plain `Status:  ` with trailing double-spaces (hard line breaks). Fix: normalise all to the README template.
13. **low** - `docs/architecture/messaging.md:38-43` and `AgentRunDeliveryDecision.cs:11-17` - The policy takes one `attempt` but neither doc nor port says
    whether it is the message's `Attempt` or `AgentRun.Attempt`. They differ (the message carries the value at publish time; `Start`
    increments the row). "Running at delivery with attempt < max => InterruptThenStart" can then pick `InterruptThenStart` for a run whose row
    already has `Attempt == MaxAttempts`: `Interrupt` fails the run, the following `Start` returns `InvalidTransition`. The `Queued/Running at max
    => DeadLetter` path also leaves the row Queued/Running (nothing fails it; only a later heartbeat sweep would). Fix: pass `run.Attempt`
    (document it), and specify that DeadLetter of a Running run first calls `Interrupt`/`Fail`.
14. **low** - `docs/architecture/messaging.md:9-15` - Topology diagram shows "rejected without requeue" -> DLQ but does not say how: a dead-letter exchange
    (`x-dead-letter-exchange`/`-routing-key` on `agent-runs`, binding for `agent-runs.dlq`). `AgentMessaging` has no constant for it. Add one line
    and a constant when the adapter is written.
15. **low** - `docs/adr/0014-agent-run-final-state-machine.md:16` - Says a stuck Queued run "is Cancelled by the sweep or a human", but messaging.md/ADR 0026 define the
    sweep as *re-publishing* Queued runs, never cancelling them. Fix wording or define the cancel rule.
16. **low** - `docs/architecture/ai-layer.md:17-35` (sequence) vs `ADR 0024` - The retry loop is drawn inside `ILlmClient` (client re-calls adapter), while ADR 0024
    says "the stage layer maps exhausted retries" and WS4 report says retry orchestration belongs to "a later infrastructure adapter". Three
    owners are implied. Fix: pick one (suggest a Domain retry helper around `ILlmClient`, since `LlmErrors.InvalidOutput` is the signal) and draw it.
    Also line 34 labels the Blocked mapping "(D3a)"; fine, but `RecordStage` requires non-blank `output`, so say what output a Blocked stage records.
17. **low** - `docs/architecture/overview.md:7` - "`TaskPilot.Domain` has exactly one project reference, Microsoft.Extensions.DependencyInjection.Abstractions": that is a *package*
    reference; Domain has zero project references. Also the overview omits the Infrastructure package references (EF Core SqlServer, EF Design, Configuration.Abstractions)
    that the brief asked to mirror "exactly as in the csproj". Lines 79-80 of the sync-flow diagram (`DB-->>A: Commit result`) show the DB answering the API; should be
    `I-->>S`/`S-->>A`. The agent-run flow has `D->>DB` (Domain does not access the DB; adapter does).
18. **low** - `docs/architecture/overview.md:125-127` - "Planned work boundaries ... do not add implementation claims" is stale; WS2-WS5 are implemented. Replace with an index of
    what exists (`AgentRun` machine, `TaskTransitions`, `ILlmClient`, `IAgentRunDispatcher`, `EfUnitOfWork` dispatch).
19. **low** - `docs/architecture/state-machines/task-status.md:73-84` (choreography) - Gaps not recorded: (a) row 1 uses `StartDoing`, valid only from ToDo; a Human->Agent
    reassign of a task in Review (rework) or Backlog starts a run whose handler gets `InvalidTransition`, so the board never shows Doing (rework needs
    `ReturnToDoing`); (b) `ActivityType.Assigned` exists but nothing records it (G4 covers the event, not the activity); (c) row 6 needs a repository query
    (`GetActiveByTaskAsync` exists, fine) but handler runs inside the UoW so `Cancel` events are dispatched in a later round: fine, just say so.
20. **low** - `docs/architecture/state-machines/refinement-round.md:58` - `Create(existingRounds, maxRounds, proposed, questions)` omits `taskItemId` and `now`; the first
    alt branch also ignores `RefinementErrors.QuestionsUnanswered` (Evaluate fails if the Analyst run produced no answers). Cosmetic.
21. **low** - `AgentRunStateMachine` migration / `schema.md:65` - `LimitsMaxAttempts` has no `CK >= 1` although `RunLimits.Create` rejects `< 1`; the other three limit columns
    have none either (consistent, not a regression). Consider one CK for all four limits in a later migration. `AddCheckConstraint` for `EscalationKind` is emitted
    after `Attempt` (cosmetic ordering only).
22. **low** - Reports vs reality: WS2 report says "No files outside ownership broke; no edits made outside owned files" - true; WS3 report asks the lead to add rule-coverage
    "T-32"; the lead recorded it as T-33 because T-32 existed (correct, report text just stale). WS5 report says `docker compose config` passed; compose has a worker
    `Messaging__RabbitMq__*` environment that nothing reads yet and the worker has no DB connection string (`AddInfrastructure` requires `ConnectionStrings:TaskPilot`),
    pre-existing but now more visible. WS4 report verification count (793) is a pre-merge number; consistent with its branch.
23. **low** - D-coverage summary (no action beyond above): D1 ADR 0002 + csproj/`DependencyConventionTests`; D2 ADR 0004/0009/0020 + no SDK types in Domain (verified);
    D3a-e ADR 0010-0014 + code + 12+ tests; D4 ADR 0015-0017 + `TaskTransitions` (15 is Proposed per brief); D5 ADR 0018 + task-status.md choreography (handlers
    are documented only; none built, as intended); D6 ADR 0020-0024 (0021 Proposed per brief) + ports; D7 ADR 0025-0029 + ports + `AgentRunDeliveryDecision`
    + compose; gaps are findings 2, 3, 13 (heartbeat, handler-queued publish, attempt source).
