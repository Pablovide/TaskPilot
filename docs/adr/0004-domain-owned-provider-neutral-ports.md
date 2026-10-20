# ADR 0004 - Domain-owned provider-neutral ports

- Status: Accepted
- Date: 2026-10-20

## Context

Domain behavior needs persistence and external capabilities without depending on vendor SDKs or infrastructure libraries. (D2)

## Decision

Define ports and their contracts in TaskPilot.Domain using TaskPilot-owned types and provider-neutral .NET types. Infrastructure adapters translate to EF Core, LLM SDKs, RabbitMQ.Client, and LibGit2Sharp.

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
