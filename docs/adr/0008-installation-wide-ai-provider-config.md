# ADR 0008 - Installation-wide AiProviderConfig singleton

- Status: Accepted
- Date: 2026-10-20

## Context

AI configuration belongs to the installation, not to an individual task or user. Persistence needs a stable identity while callers should not invent arbitrary IDs. (A-8)

## Decision

Represent one AiProviderConfig aggregate with AiProviderConfigId.Instance and expose repository GetAsync, AddAsync, and UpdateAsync operations.

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
