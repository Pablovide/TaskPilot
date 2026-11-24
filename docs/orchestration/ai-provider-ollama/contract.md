# Task 3.5a phase 1 contract - AI provider layer: abstraction + local Ollama provider

Section 2 of the lead prompt, verbatim (O1-O13), followed by the lead amendments C1-C18 written in phase 1 after reading the code.
Where an amendment and O disagree, the amendment wins (it only settles what O leaves open or what the code forces).

## Fixed decisions (O1-O13, verbatim)

```
O1  Scope. Built: Infrastructure adapter for `ILlmClient` over Microsoft.Extensions.AI
    `IChatClient`; `ILlmClientFactory` selecting by `ProviderKind`; the Ollama adapter; the
    structured-output pipeline (JSON schema from the output type, provider structured-output
    settings, strict parsing and validation into `T`); usage and model mapping; error mapping to
    `LlmErrors`; `ISecretProtector` implementation; GetAiProvider, ConfigureAiProvider,
    TestAiProvider (real); admin "AI provider" tab; the Ollama service in compose made usable
    (model pull, healthcheck, configuration); the R12 activity fields (O9). Not built (phase 2):
    any commercial adapter — `ProviderKind.Commercial` is accepted by the domain and the API as
    today, but the factory returns a client whose every call fails with
    `Llm.ProviderNotSupportedYet` ("The commercial provider arrives in phase 2 of task 3.5a") and
    TestAiProvider answers `ok: false` with that sanitized message; the admin form shows the
    Commercial option disabled with "Available in a later iteration". Not built (later tasks):
    agent stages, prompts, analyst/pipeline runs (3.6/3.7), the stage retry helper (ai-layer.md
    D3a; owned by 3.6), Git repository context (`IRepositoryContextProvider`, task 3.5b), token
    budget enforcement per run (3.6/3.7; only per-call `MaxOutputTokens` here).
O2  Layering. Domain.Contracts keeps the ports; change them only where O3-O9 say so, provider
    neutral, with unit tests. All SDK types (Microsoft.Extensions.AI, OllamaSharp) stay in
    Infrastructure.Impl (a dependency-convention test asserts no Domain assembly references
    them). Application services for the admin operations in Domain.Impl (Agents/Providers/...),
    Result-based, `now` passed by the controller, thin controllers with the shared helpers,
    Administrator policy (parity test). The factory and clients are registered once in
    Infrastructure and used by both Api and Worker.
O3  Client contract (`ILlmClient.CompleteAsync<T>`): exactly one provider attempt per call (the
    retry loop belongs to the stage helper of 3.6, ai-layer.md). Steps: build the chat messages
    (system prompt + messages), set `MaxOutputTokens`, `Temperature`, the structured-output format
    from `LlmOutputSchema` (JSON schema), call the provider with a timeout and the caller's
    cancellation token, parse the text into `T` with strict System.Text.Json options (camelCase,
    no trailing commas, unmapped members disallowed, required members enforced), validate that
    the parsed object satisfies the schema's required properties and enums (implement a small
    validator for the subset of JSON Schema that `JsonSchemaExporter` produces for the six output
    contracts: type, properties, required, enum, items, nullable; no new package), and return
    `LlmCompletion<T>(Value, RawText, Usage, Model)`. Failures map to: invalid or non-conforming
    output -> `Llm.InvalidOutput` (the raw text is kept for the caller through a new
    `LlmFailure`/error metadata or an `LlmCompletionFailure` record; architect's call, provider
    neutral, DECISION); connection refused / DNS / timeout / 5xx -> `Llm.ProviderUnavailable`;
    429 -> `Llm.RateLimited`; model not found on the server -> new `Llm.ModelNotAvailable`;
    request too large for the model's context -> new `Llm.ContextTooLarge` if detectable,
    otherwise ProviderUnavailable with a log line. Cancellation by the caller propagates as
    OperationCanceledException, never as a Result failure.
O4  Schemas. `LlmOutputSchema` instances for the six output contracts (AnalystOutput,
    PlannerOutput, ArchitectOutput, ImplementerOutput, ReviewerOutput, TesterOutput) are generated
    once from the C# records with System.Text.Json `JsonSchemaExporter` (built into .NET 10), with
    a transform that marks non-nullable properties required and closes objects
    (additionalProperties false), cached in a static catalogue in Domain.Impl or Infrastructure
    (architect's call; Domain may not reference SDKs, System.Text.Json is fine). A unit test
    snapshots each generated schema to docs/architecture/ai-schemas/<name>.schema.json (golden
    files) so a change to an output record shows up in review.
O5  Ollama adapter.
    - OllamaSharp `OllamaApiClient` used as Microsoft.Extensions.AI `IChatClient` (it implements
      it), endpoint from `AiProviderConfig.Endpoint` (in compose: http://ollama:11434), model from
      `AiProviderConfig.Model`. Structured output through `ChatResponseFormat.ForJsonSchema` so
      Ollama's `format` receives the schema; `stream: false`.
    - Timeouts: configurable `Ai__Ollama__RequestTimeoutSeconds` (default 300; CPU inference is
      slow) and a short `Ai__Ollama__ConnectTimeoutSeconds` (default 5). One HttpClient per
      endpoint via IHttpClientFactory (named client), no socket exhaustion; the factory caches the
      IChatClient per (kind, endpoint, model) and drops the cache when `AiProviderConfigChanged`
      is handled (an in-process handler; the Worker reloads on the next run, DECISION).
    - Usage: input/output tokens from the response (`prompt_eval_count` / `eval_count` as exposed
      by MEAI `UsageDetails`); when the server omits them, estimate as characters / 4 and mark the
      TokenUsage as estimated if the value object supports it, else record a DECISION.
    - Model name in `LlmCompletion.Model` = the model the server reports (falls back to the
      configured one).
    - Endpoint safety (SSRF, admin.yaml): only absolute http/https; the TestAiProvider message is
      fixed and sanitized; no response body, address or exception text leaves the server; logs
      never contain prompts or outputs at Information level (Debug only, and only in Development).
O6  Docker / Ollama service.
    - Keep the `ollama` service behind profile `ai` (the default stack stays light), pin the image
      to a specific version tag instead of `latest`, healthcheck that really proves the server
      answers (`ollama list` or an HTTP probe to /api/tags), named volume for models.
    - One-shot `ollama-pull` service (same profile, `depends_on: ollama: service_healthy`) that
      pulls `${OLLAMA_MODEL}` and exits 0; the api and worker do NOT depend on Ollama being up
      (the provider being down is a runtime condition reported by TestAiProvider, not a startup
      failure).
    - Defaults in .env.example: `OLLAMA_MODEL=qwen2.5:3b` for development (DECISION: good
      structured-output support at a CPU-friendly size; the evaluation of task 4.x may change it)
      and `OLLAMA_TEST_MODEL=qwen2.5:0.5b` used by the E2E/CI job to keep downloads small. Seed:
      when `Seed__DemoData=true` and `Seed__AiProvider=ollama` (new key, default off), the
      bootstrap creates an Ollama provider config pointing at http://ollama:11434 with
      `${OLLAMA_MODEL}` (idempotent, never overwrites an existing config).
    - Optional GPU: a `docker-compose.gpu.yml` override that adds the NVIDIA device reservation to
      the ollama service, documented in running-locally.md; never required.
    - running-locally.md: how to start with AI (`docker compose --profile ai up --build`), how to
      pull another model, disk/RAM expectations, how to wipe the model volume.
O7  Secrets. `ISecretProtector` implemented with AES-GCM (System.Security.Cryptography, no package):
    256-bit key from `Secrets__EncryptionKey` (base64, required at startup outside Development;
    Development generates an ephemeral key and logs a warning), random 96-bit nonce per value,
    stored format versioned (`v1:<keyId>:<nonce>:<ciphertext+tag>` or equivalent inside
    `EncryptedSecret`), keyId from `Secrets__KeyId` so a later rotation can decrypt old values.
    The plaintext key is never logged, never returned (GetAiProvider exposes only `hasApiKey`),
    never put in exception messages. Ollama does not need a key; the protector is built now
    because ConfigureAiProvider handles `apiKey` for every kind and phase 2 depends on it.
    .env.example gets a dev placeholder clearly marked as such.
O8  Admin operations.
    - GetAiProvider: 404 `Agents.ProviderNotConfigured` when never configured (add the error if
      missing), otherwise the contract's AiProvider (never the key).
    - ConfigureAiProvider: upsert per admin.yaml (201 first time, 200 after; `apiKey` write-only;
      omitted key keeps the stored one; Commercial without a stored or given key ->
      Agents.ApiKeyRequired; Ollama without endpoint -> Agents.EndpointRequired; protect the key
      with ISecretProtector before it reaches the domain). Raises AiProviderConfigChanged; its
      activity is out of scope (not a task event).
    - TestAiProvider: loads the saved config, runs a tiny structured completion through the real
      `ILlmClient` (a fixed prompt asking for `{ "ok": true }` against a one-property schema,
      `MaxOutputTokens` 16, temperature 0) with a 60 s cap, returns `ok`, `kind`, `model`,
      `latencyMs`, and a fixed sanitized `message` per failure class (unreachable, model not
      available, invalid output, rate limited, not supported yet). Rate limited per admin with a
      new limiter policy (e.g. 5 per minute), 429 problem as the others.
    - Contract changes if needed (new error codes, `message` values as an enum-like list in the
      description) go through O11.
O9  R12 (moved here from 3.4): ActivityEntry gains nullable `Model` (string, max 200) and nullable
    `EstimatedCostUsd` (decimal(18,6)), with a migration; ActivityEntryDto and the contract gain
    both fields (additive); the timeline chip of 3.4 shows model and cost when present. A
    provider-neutral `ILlmPricing` port with a configuration-backed implementation
    (`Ai__Pricing__<model>__InputPerMTokUsd`, `...OutputPerMTokUsd`); Ollama models always cost 0
    (local inference; the energy cost is discussed in the report, not computed). No entry is
    written by this phase (agents arrive in 3.6/3.7); the fields and the pricing are ready and
    unit tested.
O10 Web: admin "AI provider" tab enabled (code-only per ADR 0078, tokens and existing components
    only). Form: provider kind (Ollama enabled, Commercial disabled with the note of O1), model
    (text input with a hint showing `${OLLAMA_MODEL}` examples; no model listing endpoint in phase
    1, DECISION), endpoint (prefilled http://ollama:11434 for Ollama), max tokens per run, API key
    field hidden for Ollama (shown, write-only, with "a key is stored" state, for Commercial when
    phase 2 enables it). Save -> ConfigureAiProvider; "Test connection" -> TestAiProvider, result
    shown inline in a live region (ok with model and latency, or the sanitized message); loading
    state while the (possibly slow) test runs; 404 on first load shows the empty form with
    "No provider configured yet". Errors via toProblemView. Rename the admin page title from
    "Admin" placeholder text if it still mentions AI only.
O11 Contract and errors. Every new field, error code and limiter goes into docs/api (admin.yaml,
    tasks.yaml for ActivityEntry, components), re-bundled, lint 0/0, the Api.Tests JSON fixture
    regenerated, authorization parity green (the three operations are Administrator),
    runtime-vs-contract parity with no differences, conventions error table rows, a unit test
    per new error. coverage.md implementation status (expected 47/64) and the "Domain changes
    requested" list pruned (R12, ProviderNotConfigured). Remove `501` from the three operations.
    ai-layer.md: replace "Infrastructure adapter plan" with the built design, resolve the "Open
    vendor question" as "Anthropic API, phase 2 of 3.5a (Pablo, 24/11/2026)", add the O3 error
    table and the O4 schema rule.
O12 Packages (latest stable compatible with .NET 10, central package management, added by the
    lead in phase 1, nothing else): NuGet `Microsoft.Extensions.AI`,
    `Microsoft.Extensions.AI.Abstractions`, `OllamaSharp`, `Microsoft.Extensions.Http` (only if
    IHttpClientFactory is not already available to Infrastructure.Impl). If OllamaSharp's MEAI
    integration does not work with the chosen MEAI version after reasonable effort, record FAILED
    and implement the Ollama `/api/chat` call with HttpClient + System.Text.Json behind the same
    IChatClient-free adapter (no other package).
O13 Tests (no other new packages).
    - Domain.Tests / Domain.Impl tests: admin services (every error branch, key kept on update,
      key protected before the domain), pricing, schema catalogue golden files, validator (required,
      enum, nested, arrays, nullable, extra property refused).
    - Infrastructure tests without a live server: the adapter against a fake `IChatClient` and
      against a fake HttpMessageHandler replaying recorded Ollama /api/chat JSON (success with
      usage, missing usage, malformed JSON, schema violation, 404 model, connection refused,
      timeout, 429, cancellation); AES-GCM protector round trip, tamper detection, wrong key id,
      no plaintext in ToString/exception messages; factory selection and cache invalidation.
    - Live Ollama tests (opt-in): an xUnit trait/category `LiveOllama` skipped unless
      `TASKPILOT_OLLAMA_URL` is set; they run each of the six output contracts once against
      `${OLLAMA_TEST_MODEL}` with a minimal prompt and assert the value parses (record which
      contracts the small model fails; that is evaluation data, not a test failure: mark them
      `Skip` with the reason if they are flaky, DECISION).
    - API E2E (web/e2e/api-ai-provider.spec.ts, compose WITH profile `ai` and the test model):
      GetAiProvider 404 before configuring; member -> 403 on all three; configure Ollama -> 201,
      again -> 200; GET never contains a key; TestAiProvider ok true with model and latency;
      configure a wrong model -> test ok false with the model-not-available message; wrong endpoint
      -> ok false unreachable, response time bounded; Commercial -> ok false not-supported-yet;
      rate limit -> 429 after the budget.
    - UI E2E (web/e2e/admin-ai-provider.spec.ts): an admin configures Ollama and tests the
      connection through the UI; screenshots 1440x900 of the tab (empty, saved, test ok, test
      failed) to docs/orchestration/ai-provider-ollama/screens/.
    - CI: the e2e job starts the stack with `--profile ai`, `OLLAMA_MODEL=${OLLAMA_TEST_MODEL}`,
      caches nothing it cannot (document the expected pull time); if the pull makes the job too
      slow or flaky, split a separate `e2e-ai` job that only runs the AI specs and keep the
      existing e2e job without the profile (DECISION). The rest of the suite stays green without
      Ollama running.
```

## Lead amendments (C1-C18, phase 1)

C1  Base: `feat/ai-provider-ollama` from `main` @ dd7c718 (3.4 merged). Packages added by the lead (c27ed48), central management:
    `Microsoft.Extensions.AI` 10.11.1, `Microsoft.Extensions.AI.Abstractions` 10.11.1, `OllamaSharp` 5.5.2, `Microsoft.Extensions.Http`
    10.0.13, referenced ONLY by `TaskPilot.Infrastructure.Impl`. DECISION: the MEAI 10.x line, not 11.0.1: MEAI 11 on net10.0 pulls
    `Microsoft.Extensions.*` and `System.Text.Json` 11.0.0 into this .NET 10 app (with transitive pinning on); 10.11.1 depends on exactly
    the 10.0.13 line the repo already uses, and OllamaSharp 5.5.2 needs MEAI >= 10.8.0. `IHttpClientFactory` was not available to
    Infrastructure.Impl (no shared framework), hence `Microsoft.Extensions.Http`.

C2  Docker: the Ollama image is pinned to `ollama/ollama:0.40.18` (latest stable release on 24/11/2026). The lead pre-pulled the image
    and `qwen2.5:0.5b` into the compose project's model volume `taskpilot_taskpilot-ollama-data` (status.md records the result). The
    host exposes no GPU runtime to Docker (runc only): every run is CPU inference.

C3  Agents: the Codex probe succeeded (status.md M2). WS3 (compose + docs) goes to Codex, every other workstream to Claude Code (M3).

C4  Where the shared JSON code lives (O3/O4 "architect's call", forced by the project graph): Infrastructure.Impl references only
    Domain.Contracts, and the 3.6 stages in Domain.Impl must build `LlmRequest`s with the same schemas. So the schema catalogue, the
    shared strict `JsonSerializerOptions` (`LlmJson.Options`: camelCase, enums as camelCase strings, `Score` as an integer, unmapped
    members disallowed, `RespectRequiredConstructorParameters` and `RespectNullableAnnotations` on, no trailing commas) and the small
    schema validator live in `Domain.Contracts/Agents/Llm/Schemas/` (System.Text.Json only, no SDK). WS0 owns them; WS1 calls
    `LlmJson.Options` to parse and the validator to check, never its own options.

C5  Usage estimate: `TokenUsage` is persisted (AgentRun, ActivityEntry), so it does not get an "estimated" flag. `LlmCompletion<T>`
    gains a trailing `bool UsageEstimated = false` (WS0); WS1 sets it when it estimated characters / 4.

C6  Failure metadata (O3 "architect's call"): WS0 decides between a failure record carried with the Result and a new completion
    result type, provider neutral, with the raw text kept for `Llm.InvalidOutput` and nothing provider-specific; `ILlmClient`'s
    signature may change if needed (there is no caller yet). WS0 documents it in its report "API for WS1/WS2/WS4" section.

C7  New error codes (WS0, Domain.Contracts, one unit test each, contract + conventions rows): `Llm.ModelNotAvailable`,
    `Llm.ContextTooLarge`, `Llm.ProviderNotSupportedYet` (message of O1), `Agents.ProviderNotConfigured` (NotFound, 404). The 429 on
    TestAiProvider uses the existing `Http.TooManyRequests` problem.

C8  TestAiProvider messages: WS0 fixes the exact sanitized `message` strings per failure class (unreachable, model not available,
    invalid output, rate limited, not supported yet, and a generic one) in admin.yaml's description and in a Domain.Contracts constant
    class; WS2 returns them, WS4 shows them, WS5 asserts them.

C9  O9 fields: WS0 adds `Model` / `EstimatedCostUsd` to `ActivityEntry` (factory overload, validation: model max 200, cost >= 0), the EF
    configuration (`Persistence/Configurations`, not a convention file), the read model, `ActivityEntryDto`, the read store mapping and
    the contract, so the runtime parity holds after WS0. The LEAD writes the migration (phase 2). `ILlmPricing` port: WS0;
    configuration-backed implementation: WS2.

C10 The `AiProviderConfigChanged` handler that drops the client cache is an Infrastructure handler (WS1); the 3.4 assembly scan only
    covers Domain.Impl, so WS1 registers it explicitly in `AddInfrastructure` (allowed DI edit) and checks it is found by the dispatcher.

C11 Admin services (WS2) in `Domain.Impl/Agents/Providers/`; registration lines in `DomainServiceCollectionExtensions.cs` (WS2 only in
    phase 3, as 3.4 M5). The TestAiProvider limiter policy: WS2 may add exactly one policy to `AuthServiceCollectionExtensions.cs` and
    its name constant (only phase-3 worker touching it; same reasoning as 3.4 M5).

C12 Secrets config keys: `Secrets__EncryptionKey` (base64, 32 bytes) and `Secrets__KeyId`. WS2 implements and validates at startup
    (fail fast outside Development); WS3 passes both to the `api` and `worker` services in compose and puts dev placeholders in
    .env.example (the repo's .env.example runs Development, so the e2e stack works with the placeholder).

C13 Seed `Seed__AiProvider=ollama` (O6): the LEAD implements it in the seeder after WS2 (DemoDataSeeder is lead-only, and it needs
    WS2's protector-free Ollama config path); WS3 documents the key and passes it through compose.

C14 CI (O13): WS3 writes the proposed `ci.yml` change in its report (exact YAML); the LEAD applies it.

C15 Web (WS4) owns `web/src/app/(app)/admin/page.tsx` (to enable the tab), `web/src/components/admin/**`, `web/src/lib/api/**`,
    `web/src/lib/activity.ts` and `web/src/components/task/ActivityTimeline.tsx` (model/cost on the chip), `docs/design/components.md`.

C16 Ollama `/api/tags` exists, so a model-listing endpoint would be possible, but O10 says no listing in phase 1: the form takes text.

C17 Figma: no frame exists for the AI provider tab (code-only, ADR 0078); no Figma step in this task.

C18 ADR ranges unchanged (0093 last taken): WS0 0094-0096, WS1 0097-0098, WS2 0099, WS3 0100, WS4 0101, WS5 0102.
