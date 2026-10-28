# ADR 0002 - Layered DDD with application logic in Domain

- Status: Accepted
- Date: 2026-10-20

## Context

The project needs a clear dependency direction and composition roots. The TFG report lists “Domain, Application, Infrastructure, API”, but the decision of 2026-10-07 deliberately keeps application logic with the domain model. (D1)

## Decision

Use Domain for model, rules, application services, and ports; Infrastructure implements ports; Api and Worker are hosts. Do not add an Application project.

## Options considered

- Separate `TaskPilot.Application` project (the four layers of the TFG report: Domain, Application, Infrastructure, API): rejected because with a single deployable backend it would be a pass-through layer: services would only forward to aggregates and ports, doubling the files to change per feature. The decision of 2026-10-07 rejected it.
- Anemic Domain with all logic in services: rejected because loses the aggregate invariants already covered by the unit tests.

## Consequences

The report's layer table (Domain, Application, Infrastructure, API) deviates from the code and must be corrected there. `TaskPilot.Domain` must stay free of infrastructure packages (only `Microsoft.Extensions.DependencyInjection.Abstractions`), enforced by `DependencyConventionTests`. If the application logic grows, extracting an Application project later is a mechanical move.

Addendum (ADR 0066): Domain and Infrastructure are each split into a `.Contracts` and an `.Impl` project; the rule above applies to `TaskPilot.Domain.Contracts` and `TaskPilot.Domain.Impl`.
