# ADR 0002 - Layered DDD with application logic in Domain

- Status: Accepted
- Date: 2026-10-20

## Context

The project needs a clear dependency direction and composition roots. The TFG report lists “Domain, Application, Infrastructure, API”, but the decision of 2026-10-07 deliberately keeps application logic with the domain model. (D1)

## Decision

Use Domain for model, rules, application services, and ports; Infrastructure implements ports; Api and Worker are hosts. Do not add an Application project.

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
