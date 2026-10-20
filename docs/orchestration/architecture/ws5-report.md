# WS5 messaging report

## Summary

Added Domain messaging ports and contracts, a pure AgentRun delivery policy, RabbitMQ compose configuration, architecture guidance,
and five ADRs. Existing domain tests pass with the new decision-policy coverage.

## Files

- `src/TaskPilot.Domain/Common/Messaging/**`: dispatcher ports, event handler contract, message, topology constants, and sweep options.
- `src/TaskPilot.Domain/Agents/Runs/AgentRunDeliveryAction.cs` and `AgentRunDeliveryDecision.cs`: status/attempt policy in the
  owning module, preserving the Common dependency boundary.
- `src/TaskPilot.Domain.Tests/Common/Messaging/AgentRunDeliveryDecisionTests.cs`
- `docs/architecture/messaging.md`, `docs/adr/0025-*.md` through `0029-*.md`
- `docker-compose.yml`, `.env.example`

## Decisions implemented

- **D7:** Durable RabbitMQ direct exchange/queue/DLQ topology; persistent `RunAgentRun` payload; `IAgentRunDispatcher`; sweep
  policy; consumer decision; event dispatcher and handler ports.
- **D1/D2:** Domain-owned contracts stay free of EF and broker client types. The consumer decision is in `Agents/Runs` because
  the existing module boundary forbids `Common` from depending on `AgentRunStatus`.
- **D7:** Publish-after-commit and sweep-based recovery are documented; no outbox persistence was added.

## Tests added

- `AgentRunDeliveryDecisionTests`: Queued, Running, terminal, exhausted, and invalid attempt/limit cases.

## Verification

- `dotnet build TaskPilot.slnx -c Release` — PASS, 0 warnings.
- `dotnet format TaskPilot.slnx --verify-no-changes` — PASS.
- `dotnet test TaskPilot.slnx -c Release` — PASS, 800 passed.
- `docker compose config` — PASS. Compose rendered successfully; unset environment variables produced warnings because the local
  `.env` is absent. Docker daemon status was not needed for config validation.

## DECISION items

- Invalid delivery attempts (`attempt < 0`) or limits (`maxAttempts < 1`) map to `DeadLetter`; this is documented inline in the
  policy and treats malformed delivery metadata as poison.
- The status-based pure function lives in `Agents/Runs` rather than `Common/Messaging` so `Common` does not gain a dependency on
  another domain module.
- The required `IDomainEventHandler<TDomainEvent>` name triggers analyzer CA1711; a narrowly scoped pragma preserves the contract
  name required by the brief.

## Requests for changes outside owned files

- **Lead:** update `EfUnitOfWork.SaveChangesAsync` to dispatch collected domain events before clearing them, persist handler-created
  changes atomically, and publish integration messages only after commit; clear/restore events only after successful persistence
  and dispatch bookkeeping. Add adapter registrations and transaction/error semantics. The concrete requested sequence is in
  `docs/architecture/messaging.md`.
- **Lead:** add Worker startup/periodic sweep and the RabbitMQ consumer/publisher adapters in the appropriate host/infrastructure
  files; this task adds only Domain ports and compose configuration.
