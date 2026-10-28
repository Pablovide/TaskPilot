# ADR 0066 - Split Domain and Infrastructure into Contracts and Impl projects

- Status: Proposed
- Date: 2026-10-28

## Context

`TaskPilot.Domain` mixed the model and ports with the few application services, and `TaskPilot.Infrastructure` mixed the types other layers need (options, outcomes) with the EF Core and RabbitMQ adapters. Hosts and tests could not depend on the abstractions without also pulling the implementations, and nothing stopped the model from referencing a service.

## Decision

Four projects replace the two:

| Project | Holds | References |
|---|---|---|
| `TaskPilot.Domain.Contracts` | aggregates, entities, value objects, Ids, domain events, `Result`/`DomainError`, ports (repositories, `IUnitOfWork`, LLM and messaging ports, `ICurrentUser`, `IProjectAccessService`...), read models | none, no packages |
| `TaskPilot.Domain.Impl` | application services (`AuthService`, `BootstrapAdminService`, `ProjectQueries`, `BoardQueries`) and `AddDomain()` | Domain.Contracts, DI abstractions |
| `TaskPilot.Infrastructure.Contracts` | what other layers consume from infrastructure: `RabbitMqOptions`, `DemoSeedOutcome`, `IDemoDataSeeder`, `IDependencyProbe` | Domain.Contracts |
| `TaskPilot.Infrastructure.Impl` | `TaskPilotDbContext`, configurations, repositories, migrations, read stores, RabbitMQ and identity adapters, seeding, probes, `AddInfrastructure()` | Domain.Contracts, Infrastructure.Contracts, EF Core, Identity.Core, RabbitMQ.Client |

Hosts (Api, Worker) reference all four and are the only composition roots. Source namespaces do not change (`TaskPilot.Domain.*`, `TaskPilot.Infrastructure.*`): the split moves files between assemblies, so no `using` changes and the namespace-matches-folder convention test now checks both Domain folders against the shared root.

## Options considered

- Rename namespaces to match the assemblies (`TaskPilot.Domain.Contracts.*`): rejected for now, it touches every file and test for no behavioural gain; reversible later with a mechanical rename.
- Put aggregates in Impl: rejected, the persistence mapping and every host would depend on Impl and the contracts project would carry no model.
- One project per module: rejected, premature for one deployable backend (ADR 0002).

## Consequences

The convention tests (dependencies, layout, aggregates, ports) run over both Domain assemblies. `Domain.Contracts` can no longer reference a service by construction. `dotnet ef` uses `--project TaskPilot.Infrastructure.Impl`. Dockerfiles copy four library projects. Adding an interface for an adapter that a host or test consumes now means adding it to `Infrastructure.Contracts`.
