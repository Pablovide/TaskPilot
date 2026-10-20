# ADR 0004 - Domain-owned provider-neutral ports

- Status: Accepted
- Date: 2026-10-20

## Context

Domain behavior needs persistence and external capabilities without depending on vendor SDKs or infrastructure libraries. (D2)

## Decision

Define ports and their contracts in TaskPilot.Domain using TaskPilot-owned types and provider-neutral .NET types. Infrastructure adapters translate to EF Core, LLM SDKs, RabbitMQ.Client, and LibGit2Sharp.

## Options considered

- Domain depends on `Microsoft.Extensions.AI`, `RabbitMQ.Client` or `LibGit2Sharp` types directly: rejected because ties the rules and tests to vendor SDK versions and makes swapping a provider a Domain change.
- Ports declared in Infrastructure: rejected because the dependency would point from the model to the adapter, inverting the layering of ADR 0002.

## Consequences

Each port needs a small TaskPilot-owned request/response type and an adapter that translates it. Domain tests can use plain test doubles. See ADR 0020 (LLM), 0023 (repository context), 0022 (secrets), 0025 (messaging).
