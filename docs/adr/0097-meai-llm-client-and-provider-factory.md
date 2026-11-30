# ADR 0097 - Microsoft.Extensions.AI LLM client and provider factory

- Status: Accepted
- Date: 2026-11-24
- Implements: O1, O2, O3, O5, C4, C10 of task 3.5a (`docs/orchestration/ai-provider-ollama/contract.md`)
- Relates to: [0094](0094-provider-neutral-llm-client-contract.md), [0095](0095-structured-output-schemas.md), [0098](0098-ollama-provider.md), `docs/architecture/ai-layer.md`

## Context

ADR 0094 fixed the provider-neutral port (`ILlmClient`, `LlmResult<T>`). Phase 1 of task 3.5a needs its first adapter, and phase 2 a
commercial one. Both should share the structured-output pipeline (messages, schema, timeout, strict parse, usage, error mapping) and
differ only in how the `IChatClient` is built.

## Decision

- **One pipeline over any `IChatClient`.** `MeaiLlmClient` (Infrastructure.Impl, `Ai/`) implements `ILlmClient` over a Microsoft.Extensions.AI
  `IChatClient`. A provider adapter is only the creation of that `IChatClient`. All SDK types stay in Infrastructure.Impl (ADR 0094 convention test).
- **One attempt.** `CompleteAsync<T>` makes exactly one `GetResponseAsync` call: `ChatOptions.MaxOutputTokens`, `Temperature` and
  `ResponseFormat = ChatResponseFormat.ForJsonSchema(schema, typeof(T).Name)` with `LlmOutputSchema.JsonSchema` verbatim. A linked token
  (caller token + `RequestTimeoutSeconds`) bounds the call. The text goes through `LlmOutputParser.Parse<T>` (ADR 0095); a violation is
  `LlmFailure.InvalidOutput(rawText, violation, usage, model, estimated)`.
- **Request check.** `OutputSchema.OutputType != typeof(T)`, a non-positive `MaxOutputTokens` or an unparsable schema is `Llm.InvalidRequest`, before any call.
- **Error mapping by type and status, never by message where a type exists.** `HttpRequestException` without status (refused, DNS, reset) and
  any cancellation that is not the caller's (our timeout, an `HttpClient` cancellation) are `Llm.ProviderUnavailable`; status 5xx the same;
  429 `Llm.RateLimited`; 404 `Llm.ModelNotAvailable`. Only because OllamaSharp raises an untyped `OllamaException` carrying Ollama's JSON error
  text for other 4xx, the message is the last resort for "model ... not found" (`ModelNotAvailable`) and context length / window / exceeded
  (`Llm.ContextTooLarge`); Ollama's "invalid model name" is `ModelNotAvailable` too, and any other `OllamaException` (the server
  answered and refused the request) is `Llm.InvalidRequest` (review 1, R1-08). A 3xx is never followed (`AllowAutoRedirect = false`)
  and maps to `ProviderUnavailable` (R1-02). Anything else is `ProviderUnavailable` plus a Warning (exception type only). Caller cancellation is rethrown as
  `OperationCanceledException`, never a failure value.
- **Usage and model.** Tokens from `ChatResponse.Usage`. A missing side, or a zero count for a non-empty prompt or answer (Ollama omits
  `prompt_eval_count` for a cached prompt, OllamaSharp maps absence to 0), is replaced on both sides by characters / 4 and
  `UsageEstimated = true` (C5). Model is `response.ModelId`, else the configured model.
- **Logging.** Every failure logs one Warning with the error code, provider kind and model. Prompts, outputs, response bodies, endpoints and exception
  messages are never logged (not even at Debug: DECISION, the stages of 3.6 log their own run data).
- **Factory and cache.** `LlmClientFactory` (singleton, `ILlmClientFactory`) selects by `ProviderKind`: Ollama gets a cached `MeaiLlmClient`
  per (kind, normalized endpoint, model); Commercial gets a client whose every call returns `Llm.ProviderNotSupportedYet` with no network (phase 2
  replaces it); an Ollama configuration without an absolute http(s) endpoint (or without model) gets a client returning `Llm.InvalidRequest`.
- **`HttpClient` lifetime.** One named client per endpoint, `taskpilot-ollama-<hash of the endpoint>` (review 1, R1-01: the name is the
  `IHttpClientFactory` log category, so it must not hold the URI; the `System.Net.Http.HttpClient.taskpilot-ollama` categories are also
  filtered to Warning in the Api and Worker), created through `IHttpClientFactory` and configured
  on demand by an `IConfigureNamedOptions<HttpClientFactoryOptions>` (endpoints are runtime configuration, not startup configuration): base
  address, `SocketsHttpHandler` without redirects, with the connect timeout and a two minute `PooledConnectionLifetime`, `HttpClient.Timeout` infinite (the linked
  token enforces the request timeout). The cached client keeps its `HttpClient`; the factory pools the handler, so there is no socket exhaustion.
- **Cache invalidation.** `AiProviderConfigChangedHandler` (scoped `IDomainEventHandler<AiProviderConfigChanged>`, registered explicitly by
  `AddAi`, because the handler scan covers Domain.Impl only) clears the cache in the unit of work of the configuration change. The Worker is another process:
  it keeps its cache until restart or until a configuration with another (endpoint, model) key (DECISION: reload on next run, a changed key never hits the stale entry; a
  changed API key does not matter until phase 2).
- **Registration.** `AddAi(configuration)` is called once from `AddInfrastructure`, so Api and Worker share it.

## Consequences

- Phase 2 adds a commercial `IChatClient` and a `case` in the factory; the pipeline and its tests do not change.
- A stale in-flight call keeps the old client until it ends; the cache drop is not a cancellation.
- Behaviour on a live server is proven by the opt-in `LiveOllama` tests, not by the fakes.
