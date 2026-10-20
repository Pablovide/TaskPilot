# ADR 0021 - LLM infrastructure adapters

- Status: Proposed
- Date: 2026-10-20

## Context
Commercial and local models need a shared Domain port and separate provider implementations.

## Decision
Plan an adapter over Microsoft.Extensions.AI `IChatClient`, with Ollama through OllamaSharp and its MEAI integration. The commercial provider is deliberately unresolved pending confirmation.

## Options considered
- Build provider clients in Domain: rejected because it violates D2.
- Select a specific commercial vendor now: deferred because the brief requires confirmation.

## Consequences
No adapters or packages are added in WS4. `ProviderKind.Commercial` remains vendor-neutral.
