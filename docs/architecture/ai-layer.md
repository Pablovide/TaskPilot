# AI layer

## Component flow

```mermaid
flowchart LR
    Stage[Agent stage] --> PromptBuilder[Prompt builder]
    PromptBuilder --> Client[ILlmClient]
    Client --> Adapter[Infrastructure adapter]
    Adapter --> Provider[Configured provider]
```

The Domain owns `ILlmClient`, `ILlmClientFactory`, `ILlmPricing`, request/completion/failure contracts, the output-schema catalogue with its strict JSON options and validator, stage output records, secret protection and bounded repository-context ports. Infrastructure translates these types to provider SDKs; no provider SDK types cross into Domain.

## Structured call and invalid JSON

```mermaid
sequenceDiagram
    participant S as Stage
    participant C as ILlmClient
    participant A as Adapter
    participant P as Provider
    S->>C: CompleteAsync(request)
    C->>A: structured request
    A->>P: prompt + JSON schema
    P-->>A: malformed JSON
    A-->>C: validation error
    C->>A: retry 1 (error appended)
    A->>P: corrected prompt + schema
    P-->>A: malformed JSON
    C->>A: retry 2 (error appended)
    A->>P: corrected prompt + schema
    P-->>A: malformed JSON
    C-->>S: invalid output; stage records Blocked (D3a)
```

DECISION: the retry loop is not inside `ILlmClient` or an adapter. `CompleteAsync` makes one attempt and returns `LlmErrors.InvalidOutput` together with the raw text (`LlmFailure`, below); a Domain-level stage helper (built in task 3.6) retries with the error appended and maps the final failure to `StageOutcome.Blocked`. The diagram draws the client as one box for readability. The Blocked stage records the last raw output (`LlmFailure.RawText`) as its stage output.

The initial call plus at most two retries are allowed. Each retry appends the prior validation error. If parsing still fails, the stage outcome is `StageOutcome.Blocked`; the existing run aggregate maps that outcome to typed `EscalationKind.Blocked`.

## Output contracts

| Output contract | Consumer |
|---|---|
| `AnalystOutput` | Analyst refinement evaluation |
| `PlannerOutput` | `PipelineStage.Planner` |
| `ArchitectOutput` | `PipelineStage.Architect` |
| `ImplementerOutput` | `PipelineStage.Implementer` |
| `ReviewerOutput` | `PipelineStage.Reviewer` |
| `TesterOutput` | `PipelineStage.Tester` |

## Built design (task 3.5a, phase 1)

Phase 1 builds the provider-neutral layer and the local Ollama provider; the commercial provider is phase 2 (ADRs 0094-0096 for the Domain side, 0097-0099 for the adapter and the admin operations).

### Placement

| Piece | Lives in | Why |
|---|---|---|
| `ILlmClient`, `ILlmClientFactory`, `ILlmPricing`, `LlmRequest`, `LlmCompletion<T>`, `LlmResult<T>`, `LlmFailure`, `LlmErrors`, `AiProviderTestMessages` | Domain.Contracts | Provider-neutral ports and values |
| `LlmJson.Options`, `LlmOutputSchemas`, `LlmSchemaValidator`, `LlmOutputParser` (`Agents/Llm/Schemas/`) | Domain.Contracts | System.Text.Json only, no SDK. Infrastructure.Impl references only Domain.Contracts and the stages (3.6, Domain.Impl) must build requests with the same schemas, so both need them (C4) |
| `IChatClient` adapters, OllamaSharp, `IHttpClientFactory` named client, the client factory and its cache, secret protector | Infrastructure.Impl | The only assembly that references `Microsoft.Extensions.AI*` and `OllamaSharp`; a convention test asserts no Domain assembly does (O2) |
| Admin services (GetAiProvider, ConfigureAiProvider, TestAiProvider) | Domain.Impl | Application services, Result based |
| Pricing implementation (`ILlmPricing`, configuration-backed) and the secret protector | Infrastructure.Impl | Configuration and cryptography adapters |

### Adapter flow (`ILlmClient.CompleteAsync<T>`, one attempt)

1. Build the chat messages: the system prompt, then each `LlmMessage` by role.
2. Set `MaxOutputTokens`, `Temperature` and the structured-output format `ChatResponseFormat.ForJsonSchema(schema)` from `LlmOutputSchema.JsonSchema`; non-streaming.
3. Call the provider through the cached `IChatClient` (OllamaSharp's `OllamaApiClient` for `ProviderKind.Ollama`) with a request timeout and the caller's cancellation token.
4. Parse the answer text with `LlmOutputParser.Parse<T>(text, schema)`: strict JSON, the validator on the raw element, then binding with `LlmJson.Options`. The text is never repaired (no fence stripping).
5. Return `LlmResult.Success(new LlmCompletion<T>(value, rawText, usage, model, usageEstimated))`, or `LlmResult.Fail<T>(failure)`.

Usage comes from the response (`prompt_eval_count` / `eval_count` as `UsageDetails`); when the server omits it the adapter estimates characters / 4 and sets `UsageEstimated` (C5; `TokenUsage` itself is persisted and has no flag). `Model` is the model the server reports, falling back to the configured one.

### Factory and cache

`ILlmClientFactory.Create(AiProviderConfig)` selects by `ProviderKind`. The Ollama clients are cached per (kind, endpoint, model) over one named `HttpClient` per endpoint (`IHttpClientFactory`, named by a hash of the endpoint so the URI never reaches a log category, no redirects followed, connect timeout 5 s, request timeout `Ai__Ollama__RequestTimeoutSeconds`, default 300). `AiProviderConfigChanged` is handled in process by an Infrastructure handler that drops the cache; the Worker, a separate process, picks the change up on its next run. `ProviderKind.Commercial` returns a client whose every call fails with `Llm.ProviderNotSupportedYet` until phase 2.

### Result and failure metadata (ADR 0094)

`ILlmClient.CompleteAsync<T>` returns `LlmResult<T>`: a `LlmCompletion<T>` or an `LlmFailure(Error, RawText?, Detail?, Usage?, Model?, UsageEstimated)`. A plain `Result` only carries a `DomainError`, and the raw text of an invalid output must reach the stage helper (the Blocked stage records it), so the failure travels with the result. `LlmResult<T>.ToResult()` drops the metadata for callers that only need the error. Only `Llm.InvalidOutput` carries `RawText` and `Detail` (the first violation path, for example `$.questions[1]`, never the offending value); `Usage` and `Model` are set whenever the provider answered, so spent tokens are not lost.

### Error table

| Condition | Error | Type |
|---|---|---|
| Text is not JSON, or does not satisfy the schema, or does not bind to `T` | `Llm.InvalidOutput` (with raw text) | Validation |
| Connection refused, DNS failure, connect or request timeout, 5xx | `Llm.ProviderUnavailable` | Failure |
| Provider answered 429 | `Llm.RateLimited` | Failure |
| Model not found on the server (Ollama 404 on the model) | `Llm.ModelNotAvailable` | Failure |
| Request larger than the context window of the model, when detectable; otherwise `ProviderUnavailable` plus a log line | `Llm.ContextTooLarge` | Failure |
| Kind with no adapter yet (`Commercial`) | `Llm.ProviderNotSupportedYet` ("The commercial provider arrives in phase 2 of task 3.5a") | Failure |
| Malformed `LlmRequest` | `Llm.InvalidRequest` | Validation |
| Cancellation by the caller | not a failure: `OperationCanceledException` propagates | n/a |

TestAiProvider (admin) maps these to six fixed sanitized messages (`AiProviderTestMessages`, listed in `docs/api/modules/admin.yaml`); no response body, address or exception text leaves the server, and no prompt or output is logged at any level.

### Output schemas (ADR 0095)

Each of the six output contracts (and the one-property `ConnectionProbeOutput` of TestAiProvider) has one `LlmOutputSchema`, generated once from the C# record by `JsonSchemaExporter` over `LlmJson.Options` and a transform, cached in the static `LlmOutputSchemas` catalogue (`For<T>()`, `ByName`). The rule: every non-nullable property is `required`; every object is closed with `additionalProperties: false`; `Score` is `{ "type": "integer", "enum": [1,2,3,5,8,13] }`; an enum is a camelCase string enum; the `[Flags]` enum `ReviewFindingKinds` is a unique array of camelCase names (`["design","pattern"]`, empty array is none), the clearest shape for a model. The generated text is stable and committed as golden files in [`ai-schemas/`](ai-schemas/); a test compares them and fails with the regeneration command (`TASKPILOT_UPDATE_GOLDEN=1`), so a change of an output record shows up in review.

`LlmJson.Options` is the one parser configuration (camelCase, no integers for enums, `Score` through `Score.Create`, unmapped members disallowed, required constructor parameters and non-nullable annotations enforced, no trailing commas, comments, duplicate properties or numbers in strings). The validator checks the subset the exporter produces (`type`, `properties`, `required`, `enum`, `items`, `["x","null"]` nullable, `additionalProperties: false`) on the raw `JsonElement` before binding, so the failing path is exact; binding with the same options then repeats the structural checks as a second guard.

### Cost and activity (ADR 0096)

`ILlmPricing.EstimateCostUsd(kind, model, usage)` returns the estimated USD cost or null when the price is unknown; Ollama always costs 0 (local inference; the energy cost is not computed). `ActivityEntry` carries a nullable `Model` and `EstimatedCostUsd` (R12); no entry is written by phase 1 (agents arrive in 3.6/3.7).

### Vendor decision

The commercial provider is the Anthropic API, built in phase 2 of task 3.5a (Pablo, 24/11/2026). The Domain contract stays provider-neutral.

## Repository context (task 3.5b)

`IRepositoryContextProvider.GetContextAsync(RepositoryContextRequest)` (request: project id, optional branch, query, token budget,
optional path hints) returns `RepositoryContextResult` (`Context`, `TokensUsed`, `Commit`, `Files`, `Omitted`). The context is a
header, a compact tree, the root README and the files ranked for the query, each wrapped in `<file path="...">...</file>` with
delimiter sequences escaped; repository text is data and no instruction text is added (prompts are 3.6's job). Token counts use
`ITokenEstimator` (characters / 4, rounded up) and never exceed the budget. Only the Worker registers it (ADR 0109,
[git.md](git.md)). Agents request a sync before a run (3.6/3.7) and get `Projects.RepositoryNotSynced` until one succeeded.
