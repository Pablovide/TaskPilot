# ADR 0003 - Separate Worker host and RabbitMQ for long work

- Status: Accepted
- Date: 2026-10-20

## Context

Agent runs are long-running work and should not occupy synchronous API requests. The repository has a separate Worker host; the messaging design is defined by D7.

## Decision

Use Worker as a distinct host for agent consumers, with RabbitMQ as the planned transport for long work. RabbitMQ is not yet in docker-compose. (D3, D7)

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
