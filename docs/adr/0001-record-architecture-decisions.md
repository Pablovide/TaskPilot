# ADR 0001 - Record architecture decisions

- Status: Accepted
- Date: 2026-10-20

## Context

Document consequential architecture choices as numbered ADRs with status, context, decision, considered alternatives, and consequences. The workstream deliverables define this record format.

## Decision

Store accepted decisions in docs/adr/0001-*.md and link them from architecture documentation.

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
