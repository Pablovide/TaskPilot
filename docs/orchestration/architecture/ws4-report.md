# WS4 report: AI abstraction

## Summary

Added the Domain-owned structured LLM ports, request/completion and output contracts, validation errors, and test doubles. Documented the AI layer, adapter plan, invalid-JSON retry flow, output mapping, and commercial-vendor question. No out-of-scope production files or packages were changed.

## Files

- `src/TaskPilot.Domain/Agents/Llm/` — ports, request/schema/completion/context contracts, output records, and errors.
- `src/TaskPilot.Domain.Tests/Agents/Llm/LlmContractTests.cs` — schema and token-budget validation plus usable doubles for each port.
- `docs/architecture/ai-layer.md` — component/sequence diagrams, output mapping, and adapter plan.
- `docs/adr/0020-structured-llm-port.md` through `docs/adr/0024-invalid-json-retry-policy.md`.
- `docs/orchestration/architecture/ws4-report.md`.

## Decisions implemented

- **D6:** Added `ILlmClient.CompleteAsync<T>` and `ILlmClientFactory.Create(AiProviderConfig)` with TaskPilot-owned contracts; Domain has no SDK dependency.
- **D6:** Added secret protection and bounded repository-context ports, including positive token-budget validation.
- **D6:** Added analyst and pipeline-stage output records using existing `Score`, `StageOutcome`, and `ReviewFindingKinds` types.
- **D6:** Documented up to two invalid-JSON retries with appended validation feedback, followed by `Blocked` on exhaustion.
- **D6 / Proposed:** Documented Microsoft.Extensions.AI and OllamaSharp adapter plan; commercial vendor remains open pending confirmation.

## Tests added

- Verify output schema requires non-empty JSON schema and a result type.
- Verify repository context requests require a positive budget.
- Verify test doubles for all four ports can be called and return usable results.

## Verification

- `dotnet build TaskPilot.slnx -c Release` — passed with 0 warnings and 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes` — passed.
- `dotnet test TaskPilot.slnx -c Release` — passed, 793 tests.

## DECISION items

- Commercial provider represented by `ProviderKind.Commercial` is not selected; ADR 0021 remains Proposed pending confirmation.
- The invalid-JSON retry orchestration is specified in the AI layer design; concrete parsing/retry behavior belongs to a later infrastructure adapter.

## Requests for changes outside owned files

- None.
