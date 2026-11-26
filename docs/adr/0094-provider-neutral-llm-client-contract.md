# ADR 0094 - Provider-neutral LLM client contract

- Status: Accepted
- Date: 2026-11-24
- Implements: O2, O3, C5, C6, C7 of task 3.5a (`docs/orchestration/ai-provider-ollama/contract.md`)
- Relates to: [0008](0008-installation-wide-ai-provider-config.md), [0095](0095-structured-output-schemas.md), `docs/architecture/ai-layer.md`

## Context

`ILlmClient` was a port with no caller. Task 3.5a builds its first adapter (Ollama over Microsoft.Extensions.AI). The port returned
`Result<LlmCompletion<T>>`, whose failure side is only a `DomainError`; but an invalid model output has to reach the stage retry helper
(3.6) with the raw text, because the Blocked stage records it, and a failed attempt still spent tokens that the run budget must count.
Providers also differ in how they report usage, so the port must not leak SDK types.

## Decision

- **One attempt per call.** `CompleteAsync<T>` never retries; the retry loop belongs to the 3.6 stage helper (`ai-layer.md`, D3a).
- **Failures are values, with metadata.** `ILlmClient.CompleteAsync<T>` returns `LlmResult<T>`: a `LlmCompletion<T>` or an
  `LlmFailure(Error, RawText?, Detail?, Usage?, Model?, UsageEstimated)`. `Result<T>` was rejected because it cannot carry the payload
  without changing the shared `Result` type for every module; an exception was rejected because failures are expected values here.
  `LlmResult<T>.ToResult()` drops the metadata. `RawText` and `Detail` (the first schema violation path, never the offending value)
  are only set for `Llm.InvalidOutput`; `Usage` and `Model` are set whenever the provider answered.
- **Estimated usage.** `LlmCompletion<T>` gains a trailing `bool UsageEstimated = false`; `TokenUsage` is persisted and gets no flag.
- **Error mapping** (the adapter owns it, the table is in `ai-layer.md`): invalid or non-conforming output `Llm.InvalidOutput`;
  connection, DNS, timeout, 5xx `Llm.ProviderUnavailable`; 429 `Llm.RateLimited`; model missing `Llm.ModelNotAvailable`; request over
  the context window `Llm.ContextTooLarge`; a kind without adapter `Llm.ProviderNotSupportedYet`. All are failures of kind Failure
  (except InvalidOutput and InvalidRequest, Validation) and none is an HTTP code: TestAiProvider turns them into `200` with `ok: false`
  and one of six fixed sanitized strings (`AiProviderTestMessages`).
- **Cancellation** by the caller propagates as `OperationCanceledException` and is never a failure value, so a cancelled run is not
  recorded as a provider fault.
- **`Agents.ProviderNotConfigured`** (NotFound) is added for `GetAiProvider` and `TestAiProvider`.
- **SDK isolation.** Microsoft.Extensions.AI and OllamaSharp stay in Infrastructure.Impl; a convention test asserts that no Domain
  assembly references them.

## Consequences

- The caller of 3.6 writes `result.IsFailure && result.Error == LlmErrors.InvalidOutput` then reads `result.Failure.RawText`.
- Every adapter must fill `Failure.Usage` and `Model` when the provider answered, otherwise a run under-counts its tokens.
- Changing the shape again later (for example streaming) is a port change with its own ADR; there is still no caller to migrate.
