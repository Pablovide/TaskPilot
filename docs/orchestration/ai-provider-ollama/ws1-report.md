# WS1 report - Ollama adapter over Microsoft.Extensions.AI

Agent: Claude Code. Branch `Pablovide/feat-ai-provider-ollama-ws1` (worktree `feat-ai-provider-ollama-ws1`). Never pushed.

## Summary

`ILlmClient` / `ILlmClientFactory` are implemented in `Infrastructure.Impl/Ai/` over MEAI `IChatClient`, with the Ollama provider through OllamaSharp
5.5.2 (works with MEAI 10.11.1, no fallback needed). One pipeline (`MeaiLlmClient`) does messages, JSON-schema `format`, one attempt with a linked
timeout, strict parse through WS0's `LlmOutputParser`, usage and model mapping and error mapping. The factory caches clients per (kind, endpoint,
model) over one named `HttpClient` per endpoint, Commercial returns a no-network "not supported yet" client, and an Infrastructure handler clears the
cache on `AiProviderConfigChanged`. Live tests against `qwen2.5:0.5b` pass 9/9.

## Files

- `src/TaskPilot.Infrastructure.Impl/Ai/`: `MeaiLlmClient`, `LlmExceptionMapper`, `LlmClientFactory`, `OllamaHttpClientConfigurator`, `FailingLlmClient`,
  `AiProviderConfigChangedHandler`, `AiOllamaOptions`, `AiServiceCollectionExtensions` (`AddAi`).
- `src/TaskPilot.Infrastructure.Impl/InfrastructureServiceCollectionExtensions.cs`: one `using` and the `.AddAi(configuration)` call (O2).
- `src/TaskPilot.Api.Tests/Infrastructure/Ai/`: `AiTestSupport`, `MeaiLlmClientTests`, `OllamaWireTests`, `LlmClientFactoryTests`, `LiveOllamaTests`.
- `docs/adr/0097-...`, `0098-...`, this report.

## Decisions implemented

O1, O2 (SDK types only in Infrastructure.Impl; the one DI line), O3 (pipeline, mapping, cancellation), O5 (Ollama adapter, timeouts, named client,
cache, usage, model, endpoint check, logging), O13 (tests, live tests), C1, C4 (uses `LlmOutputParser`/`LlmJson`), C5 (`UsageEstimated`), C6 (`LlmResult`/`LlmFailure`),
C10 (handler registered explicitly and resolved through the real dispatcher). ADR 0097, 0098.

### Registration added

`AddInfrastructure` now calls `AddAi(configuration)`, which registers: `Configure<AiOllamaOptions>("Ai:Ollama")`, `AddHttpClient()`,
`IConfigureOptions<HttpClientFactoryOptions>` = `OllamaHttpClientConfigurator` (singleton), `LlmClientFactory` (singleton) also as `ILlmClientFactory`,
`IDomainEventHandler<AiProviderConfigChanged>` = `AiProviderConfigChangedHandler` (scoped). WS2 injects `ILlmClientFactory`.

## Observed OllamaSharp 5.5.2 error shapes

Recorded by `OllamaWireTests.ObservedExceptionShapes` (fake handler, real `OllamaApiClient`) and confirmed live where noted:

| Server answer | Exception thrown by `OllamaApiClient.GetResponseAsync` |
|---|---|
| 404 `{"error":"model 'nope:1b' not found"}` (live: exactly this body) | `HttpRequestException`, `StatusCode = NotFound`, message "Response status code does not indicate success: 404 (Not Found)." (body NOT in the message) |
| 429 | `HttpRequestException`, `StatusCode = TooManyRequests` |
| 500 | `HttpRequestException`, `StatusCode = InternalServerError` |
| 400 `{"error":"the prompt exceeds the context length"}` | `OllamaException` whose message is the JSON `error` text, no status, no inner exception |
| connection refused / DNS | `HttpRequestException` without status |
| timeout (our linked token) | `TaskCanceledException`/`OperationCanceledException`, caller token not cancelled |
| missing `prompt_eval_count`/`eval_count` | `UsageDetails` with 0 counts (not null): zero for a non-empty prompt/answer is treated as missing |

Real Ollama 0.40.18 success response (live, `format` = probe schema): `{"model":"qwen2.5:0.5b",...,"message":{"role":"assistant","content":"{\"ok\":true}"},"done":true,
"done_reason":"stop",...,"prompt_eval_count":36,"prompt_eval_cached_count":0,...,"eval_count":6,...}`. Request body sent by the adapter:
`{"model":...,"messages":[system,user],"options":{"temperature":0,"num_predict":16},"format":<schema object>,"stream":false}`.
The context-length body shape is from the docs/assumption: the live server was not driven into it (needs a prompt over the 32768 context). Ollama normally truncates
silently, so `ContextTooLarge` may never fire live; the mapper handles the error text if it does.

## Tests added

Api.Tests `Infrastructure/Ai` (60 + 9 live): `MeaiLlmClientTests` (fake `IChatClient`: success, request mapping, estimated usage, partial usage, malformed x4, schema violations
(extra, missing, wrong type, bad enum, other contract), wrong output type, bad max tokens, caller cancellation, linked timeout, HttpClient timeout, status mapping x7,
message fallback x3, log hygiene x2); `OllamaWireTests` (real `OllamaApiClient` + fake handler: success with counts, request body shape, missing counts, server model, malformed,
schema violation, 404 model, connection refused, timeout, caller cancellation, 429, 5xx x3, context length, other 400, observed shapes);
`LlmClientFactoryTests` (Ollama vs Commercial, cache hit, key variants, one name per endpoint, base address, ClearCache, bad endpoint x2, real dispatcher finds the handler and clears the cache,
singleton, options defaults and binding, named client configuration, `AddInfrastructure` registers the AI layer).

## Live results (`TASKPILOT_OLLAMA_URL=http://localhost:11434`, `qwen2.5:0.5b`, CPU, ollama 0.40.18)

| Contract | Result |
|---|---|
| ConnectionProbeOutput | PASS (usage 29/6, not estimated) |
| AnalystOutput | PASS |
| PlannerOutput | PASS |
| ArchitectOutput | PASS |
| ImplementerOutput | PASS on the final prompt (3/3 runs); the first, vaguer prompt ("write a tiny patch for a rename") made the model loop inside the `patch` string until `num_predict` and ended as `Llm.InvalidOutput` (evaluation data: a 0.5b model degenerates on free-form diffs) |
| ReviewerOutput | PASS |
| TesterOutput | PASS |
| Unknown model | `Llm.ModelNotAvailable` |
| Unreachable endpoint (127.0.0.1:9) | `Llm.ProviderUnavailable`, ~2 s |

Docker use: DECISION below. The ollama container was stopped afterwards (`docker compose ... stop ollama`).

## Verification (from `src/`)

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` (no env var) | Domain.Tests 1448/1448; Api.Tests 285 passed, 9 skipped (LiveOllama), 0 failed |
| live (`TASKPILOT_OLLAMA_URL` set) | 9/9 passed |
| `web/` commands, Playwright | NOT RUN: no web file touched |

Only a live server proves: the actual wire format of `/api/chat` (done live above for the probe, the six contracts, 404 and refused connection), the 5 s connect timeout of the
`SocketsHttpHandler` in `OllamaHttpClientConfigurator` (the tests check the named client's base address and infinite timeout, and the live refused-connection test goes
through a hand-built factory, not through `IHttpClientFactory`), and 429 / context-length answers from a real Ollama (replayed only).

## DECISION items

- **Docker.** The worktree compose file still says `ollama/ollama:latest` and its project name would be the directory name, so the literal `docker compose --profile ai up -d ollama` would
  pull `latest` into an empty volume. I ran the same command with `-p taskpilot` and a scratchpad override file pinning `image: ollama/ollama:0.40.18`, so only the `ollama` service ran on
  the lead's pre-pulled volume `taskpilot_taskpilot-ollama-data`; compose also created the empty volume `taskpilot_attachments` (harmless, removable by the lead). Stopped afterwards, nothing removed.
  Rejected: pulling `latest`; marking live tests NOT RUN.
- **No content logging at all (not even Debug).** Why: O5 allows Debug/Development only, but the adapter has no hosting environment and the 3.6 stages own run logging. Rejected: Debug log of prompts.
- **Zero token counts are "missing".** OllamaSharp maps absent counts to 0 and Ollama omits `prompt_eval_count` for cached prompts; estimating both sides, flagged, is safer than recording 0.
- **404 = `ModelNotAvailable`** for any 404 (a non-Ollama server at a wrong path also gives it). Rejected: parsing the body (OllamaSharp drops it).
- **Message fallback only for untyped OllamaException** (model not found, context length/window/exceeded); everything else unknown is `ProviderUnavailable` + a Warning with the exception type.
- **`MeaiLlmClient`, the handler, configurator and options are `public`** (the test project cannot see internals and `InternalsVisibleTo` needs a csproj edit, lead-only).
- **Bad endpoint/model on the Ollama config** gets a `FailingLlmClient(InvalidRequest)` since `Create` cannot return a Result.
- **Worker:** same registration; its cache is dropped only by process restart, but the cache key includes endpoint and model, so a changed config never reuses a stale client.
- **Cached clients are not disposed on clear** (in-flight calls finish; the `HttpClient` belongs to the factory).

## Requests for changes outside owned files

- Lead (optional): `InternalsVisibleTo("TaskPilot.Api.Tests")` in Infrastructure.Impl would let me make the adapter internals `internal` again.
- Lead / WS3: the worktree compose still has `ollama/ollama:latest` until WS3 merges (expected).
- Lead: remove the stray empty volume `taskpilot_attachments` if undesired (created by `compose up` of the ollama service).
- WS2: inject `ILlmClientFactory`; the TestAiProvider 60 s cap is the caller's token (the client's own cap is `Ai:Ollama:RequestTimeoutSeconds`, default 300); map `LlmResult.Error` codes through `AiProviderTestMessages`.
