# ADR 0098 - Ollama provider

- Status: Accepted
- Date: 2026-11-24
- Implements: O5, C1, C2 of task 3.5a
- Relates to: [0097](0097-meai-llm-client-and-provider-factory.md), `docs/architecture/ai-layer.md`

## Context

The local provider for development and CI is Ollama (CPU inference, `ollama/ollama:0.40.18`). OllamaSharp 5.5.2 implements Microsoft.Extensions.AI
`IChatClient` (`OllamaApiClient`), and works with MEAI 10.11.1, so no hand-written `/api/chat` client was needed.

## Decision

- **Client.** `new OllamaApiClient(httpClient, model)` over the named `HttpClient` of the endpoint (ADR 0097). Endpoint from `AiProviderConfig.Endpoint`,
  model from `AiProviderConfig.Model`; `stream: false` (observed in the request body).
- **Structured output.** `ChatResponseFormat.ForJsonSchema` becomes Ollama's `format` with the golden schema verbatim (observed: `format` is the
  schema object, `options.num_predict` = `MaxOutputTokens`, `options.temperature`). A small model can still loop or wrap text; that is `Llm.InvalidOutput` and the 3.6 retry's job.
- **Timeouts.** `Ai__Ollama__RequestTimeoutSeconds` (default 300, whole call, per-call linked token) and `Ai__Ollama__ConnectTimeoutSeconds`
  (default 5, `SocketsHttpHandler.ConnectTimeout`). A non-positive value falls back to the default.
- **Observed OllamaSharp error shapes (5.5.2).** 404, 429 and 5xx surface as `HttpRequestException` with `StatusCode` set (the JSON body is not in the message);
  other 4xx (400) surface as `OllamaException` whose message is Ollama's JSON `error` text; a refused connection is a `HttpRequestException` without status;
  our timeout is a `TaskCanceledException`/`OperationCanceledException` whose caller token is not cancelled. Ollama answers an unknown model with
  `404 {"error":"model 'x' not found"}` (live). The mapping is in ADR 0097.
- **Usage.** `prompt_eval_count` / `eval_count` through `UsageDetails`; absent or zero counts are estimated (ADR 0097).
- **Model.** The `model` of the response, else the configured one.
- **Logging.** Error code, kind and model only (ADR 0097); the endpoint is never logged: the named client carries a hash of it, and
  endpoints with user-info, query or fragment are refused at configuration (`Agents.EndpointInvalid`, review 1 R1-01).
- **Cost.** Ollama is always 0 USD (`ILlmPricing`, WS2).

## Consequences

- No Ollama model listing or pull from the app (O10/C16); the compose service pulls the model.
- OllamaSharp's untyped `OllamaException` is the only message-based classification; a later OllamaSharp that types it lets the mapper drop it.
