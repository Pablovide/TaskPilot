# ADR 0007 - Retain the TaskStatus name

- Status: Accepted
- Date: 2026-10-20

## Context

The domain contract and consumers already use TaskStatus. Renaming now would diverge from the agreed model. Implicit System.Threading.Tasks imports can create ambiguity in consumers. (A-7)

## Decision

Keep TaskStatus and use a consumer-local alias where needed, such as TaskStatus = TaskPilot.Domain.Tasks.TaskItems.TaskStatus. Revisit before adding an application layer.

## Options considered

- Keep the decision implicit in implementation: rejected because it makes architecture rationale hard to review and preserve.
- Use the alternative noted in the context (separate Application layer, provider SDK contract, arbitrary configuration identity, or unrestricted repository access): rejected because it conflicts with the stated decisions or creates avoidable coupling.

## Consequences

The architecture has explicit, reviewable boundaries. The concrete adapters and host wiring remain implementation work assigned to later workstreams; this ADR records the contract and does not claim those adapters are complete.
