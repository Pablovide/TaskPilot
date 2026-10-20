# ADR 0009 - Read-only repository access with LibGit2Sharp

- Status: Accepted
- Date: 2026-10-20

## Context

The agent needs repository context and inspection while preserving a clear separation between domain contracts and Git implementation details. D2 requires provider-neutral domain types; D6 assigns repository-context access to a port.

## Decision

Expose read-only repository access through a Domain-owned repository-context port bounded by a token budget; implement the adapter with LibGit2Sharp in Infrastructure. Do not expose LibGit2Sharp types through Domain. (D2, D6)

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
