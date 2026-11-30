# ADR 0096 - R12 activity model and cost, and the pricing port

- Status: Accepted
- Date: 2026-11-24
- Implements: O9, C9 of task 3.5a (`docs/orchestration/ai-provider-ollama/contract.md`)
- Relates to: [0088](0088-activity-data-schema-v1.md), [0089](0089-activity-entries-written-by-in-process-handlers.md), [0094](0094-provider-neutral-llm-client-contract.md)

## Context

R12 (moved here from task 3.4) asks that an agent activity shows which model produced it and what it cost. `ActivityEntry` already
has `TokenUsage`; nothing writes agent entries until tasks 3.6 and 3.7, but the schema, the read model, the contract and the pricing have
to be ready and tested before.

## Decision

- **Columns, not `data`.** `ActivityEntry` gains a nullable `Model` (max 200, `nvarchar(200)`) and a nullable `EstimatedCostUsd`
  (`decimal(18,6)`, check `>= 0`), next to `TokensIn` / `TokensOut`, so the cost of a task is a plain query and the `data` JSON (ADR 0088)
  stays free of numbers that are summed. The existing `Create` is unchanged for the 3.4 handlers; an overload takes the two values.
  Validation: a model that is empty or over 200 characters is `Tasks.ActivityModelInvalid`; a cost that is negative or outside the
  `decimal(18,6)` range is `Tasks.ActivityCostInvalid`. The EF migration is written by the lead.
- **Read side.** `ActivityEntryReadModel`, `ActivityEntryDto` and the contract (`ActivityEntry.model`, `estimatedCostUsd`, both nullable,
  both in `required` so the property is always present) gain both fields, additive for clients.
- **Pricing port.** `ILlmPricing.EstimateCostUsd(ProviderKind, string model, TokenUsage)` returns the estimated USD cost or null when the
  price is unknown (the entry then stores no cost; a guess is worse than a gap). Ollama is local inference and always 0; this is an
  implementation rule of the configuration-backed pricing (a list, `Ai__Pricing__Models__<n>__Model` / `InputPerMTokUsd` / `OutputPerMTokUsd`, because model names contain `:`; WS2, status M10), not of the
  port, so a future provider is free to price differently. The energy cost of local inference is discussed in the report, not computed.
- **Estimate, not invoice.** The field and the contract text say "estimated"; usage may itself be estimated (`LlmCompletion.UsageEstimated`).

## Consequences

- Phase 1 writes no agent entry; the fields are null on every existing entry and no data migration is needed.
- 3.6 and 3.7 write `model` from `LlmCompletion.Model` and `cost` from `ILlmPricing`; the timeline chip of 3.4 shows them when present.
