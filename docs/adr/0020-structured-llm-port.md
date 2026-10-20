# ADR 0020 - Structured LLM port

- Status: Accepted
- Date: 2026-10-20

## Context
Agent stages need typed structured output without coupling Domain to provider SDKs.

## Decision
Use one `ILlmClient.CompleteAsync<T>` call with `LlmRequest`, schema, raw output, parsed value, usage and model. `ILlmClientFactory` chooses an implementation from `AiProviderConfig`.

## Options considered
- Separate chat and JSON ports: rejected because callers require a single structured contract.
- Provider SDK types in Domain: rejected by D1/D2 layering.

## Consequences
Adapters perform provider translation and parsing; callers receive domain-owned results.
