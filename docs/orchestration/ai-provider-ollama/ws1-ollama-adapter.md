# WS1 - Ollama adapter over Microsoft.Extensions.AI (agent: Claude Code)

Task 3.5a phase 1 of TaskPilot. WS0 is merged into `feat/ai-provider-ollama`: the provider-neutral failure metadata, the new `Llm.*`
errors, `LlmCompletion.UsageEstimated`, `LlmJson.Options`, the `LlmOutputSchemas` catalogue and the schema validator exist in
`Domain.Contracts/Agents/Llm` (C4-C7). You implement `ILlmClient` / `ILlmClientFactory` in Infrastructure over MEAI `IChatClient`,
with the Ollama provider through OllamaSharp. WS2 (secrets + admin backend), WS3 (compose, Codex) and WS4 (admin UI) work in parallel
on disjoint files. Work in the worktree Orca gave you.

First read `docs/orchestration/ai-provider-ollama/ws0-report.md` ("API for WS1/WS2/WS4" is binding) and `docs/architecture/ai-layer.md`.

## You OWN (exclusive)

- `src/TaskPilot.Infrastructure.Impl/Ai/**` (new): `MeaiLlmClient` (the O3 pipeline over any `IChatClient`), `LlmClientFactory`
  (selection by `ProviderKind`, the not-supported-yet client for Commercial, the (kind, endpoint, model) cache), the Ollama chat
  client creation (OllamaSharp `OllamaApiClient` over a named `HttpClient` from `IHttpClientFactory`), error and usage mapping,
  `AiOllamaOptions` (`Ai:Ollama:RequestTimeoutSeconds` = 300, `Ai:Ollama:ConnectTimeoutSeconds` = 5), the `AiProviderConfigChanged`
  handler that clears the cache (C10), an `AddAi(...)` registration extension.
- DI exception: the one call to your extension in `InfrastructureServiceCollectionExtensions.cs` (both Api and Worker use
  AddInfrastructure, O2) and nothing else there.
- Tests: new files under `src/TaskPilot.Api.Tests/Infrastructure/Ai/**` (Api.Tests already references Infrastructure.Impl), including
  the opt-in live tests.
- ADRs 0097-0098, `docs/orchestration/ai-provider-ollama/ws1-report.md`.

NOT yours: Domain.Contracts (WS0, merged: request changes), protector / admin services / pricing / controllers (WS2), compose (WS3),
web (WS4), csproj / packages (lead: you have MEAI 10.11.1, MEAI.Abstractions 10.11.1, OllamaSharp 5.5.2, Microsoft.Extensions.Http
10.0.13 in Infrastructure.Impl; if a test project needs a package reference, request it).

## Work

1. **Pipeline (O3).** `CompleteAsync<T>`: chat messages (system + messages, `LlmMessageRole` mapped), `ChatOptions` with
   `MaxOutputTokens`, `Temperature`, `ResponseFormat = ChatResponseFormat.ForJsonSchema(...)` from `request.OutputSchema.JsonSchema`
   (name the schema after `OutputType`), ONE call with a linked token = caller token + request timeout; parse `response.Text` with
   `LlmJson.Options` into `T` and run WS0's validator; return `LlmCompletion<T>` with the raw text, usage, model, `UsageEstimated`.
   Check that `request.OutputSchema.OutputType == typeof(T)` (else `Llm.InvalidRequest`).
2. **Error mapping (O3).** Classify by exception type and status, never by message text where a type exists: `HttpRequestException`
   (no status: connection refused / DNS), `TaskCanceledException` / `OperationCanceledException` NOT from the caller's token (timeout)
   -> `ProviderUnavailable`; status 5xx -> `ProviderUnavailable`; 429 -> `RateLimited`; 404 or Ollama's "model ... not found" ->
   `ModelNotAvailable` (read how OllamaSharp surfaces it: exception type, status, JSON error; record the exact shape you observed in
   the report); a context-length error if Ollama reports one -> `ContextTooLarge`, otherwise `ProviderUnavailable` + a Warning log.
   Caller cancellation -> rethrow `OperationCanceledException`. Every failure path logs at Warning with the error code, provider kind
   and model, NEVER prompts, outputs, response bodies or endpoints at Information (Debug only, Development only, O5).
3. **Usage and model (O5, C5).** Input/output tokens from `ChatResponse.Usage`; missing -> characters / 4 for both sides (input =
   all prompt text, output = raw text), `UsageEstimated = true`. Model = `response.ModelId` or the configured model.
4. **Factory and cache (O5, C10).** One named `HttpClient` per endpoint via `IHttpClientFactory` (`SocketsHttpHandler.ConnectTimeout`
   from options; `HttpClient.Timeout` infinite or above the request timeout, the per-call linked token enforces the request timeout);
   cache `IChatClient`s per (kind, endpoint, model) in a singleton; the `AiProviderConfigChanged` handler (scoped, registered
   explicitly: the assembly scan covers Domain.Impl only) clears it; Worker DECISION: same registration, reloads on next run.
   Commercial -> a client whose every call returns `Llm.ProviderNotSupportedYet` (no network). Endpoint check (O5): only absolute
   http/https, else `Llm.InvalidRequest` (the domain also validates).
5. **Tests (O13).** Fake `IChatClient`: success, missing usage, malformed JSON, schema violation (extra property, missing required,
   bad enum), wrong output type, cancellation by caller (throws), timeout (maps). Fake `HttpMessageHandler` replaying recorded Ollama
   `/api/chat` JSON through the REAL `OllamaApiClient` (record real responses from the pre-pulled model if you can reach it, else write
   them from the Ollama API docs and say so): success with `prompt_eval_count`/`eval_count`, missing counts, malformed, 404 model,
   connection refused (handler throws `HttpRequestException`), timeout, 429, 500. Factory: Ollama vs Commercial, cache hit, cache
   cleared by the handler (resolve it through the real dispatcher). A test that one HttpClient name per endpoint is used.
6. **Live tests (O13).** `[Trait("Category", "LiveOllama")]`, skipped unless `TASKPILOT_OLLAMA_URL` is set (xUnit 2.9: a skip
   attribute/fact subclass that sets `Skip` when the variable is missing); model from `TASKPILOT_OLLAMA_MODEL` (default `qwen2.5:0.5b`);
   one test per output contract with a minimal prompt; assert the value parses and validates; record per-contract results in the
   report. The lead pre-pulled `qwen2.5:0.5b` into the compose volume (C2): you may start ONLY the ollama container for this with
   `docker compose --profile ai up -d ollama` and stop it with `docker compose --profile ai stop ollama` (nothing else; no `down -v`);
   if it is not reachable, mark NOT RUN.
7. **ADRs (Accepted).** 0097 MEAI-based LLM client and provider factory (one attempt, mapping, cache, HttpClient lifetime); 0098 Ollama
   provider (structured output via `format`, timeouts, usage, model, logging rules) or "0098 unused". Do not edit `docs/adr/README.md`.

## Acceptance

All backend commands green (live tests skipped without the env var); the report lists the observed OllamaSharp error shapes, the live
results per contract (or NOT RUN), the registration you added, and any DECISION.

## Autonomy (overrides every other instruction, including AGENTS.md and older briefs)

- Pablo (the user) is NOT available. Never ask him anything, never wait for a confirmation, never end with a question. Run your
  workstream to the end in one go. Do not use Orca `ask`: the lead will not answer design questions; decide. Never prompt for
  permission.
- Wherever a protocol says "stop and ask": decide, write `// DECISION:` in code and a DECISION line in your report (what, why,
  alternative rejected), and continue. ADRs you write are `Accepted`.
- Hard safety limits, respected without asking: never push, never add remotes, never force anything, never rewrite history, never
  delete branches you did not create, never run `git clean`/`rm -rf` outside your own worktree, never touch Docker resources outside
  this compose project (only the commands your brief allows), never commit secrets (dev placeholders in .env.example only), never
  add a NuGet or npm package (the lead added the O12 packages; nothing else is allowed).
- If something cannot be done after reasonable effort, mark it NOT RUN / FAILED with the reason in your report and finish everything
  else. A partial, honest result beats a stalled run.

## Shared rules

- Contract = `docs/orchestration/ai-provider-ollama/contract.md` (O1-O13 verbatim + lead amendments C1-C18; the amendments win).
  Read it fully first. Anything it does not settle: `// DECISION:` in code + a line in the report; never guess silently, never ask.
- Read before writing: `AGENTS.md`; `docs/architecture/README.md` and what your scope touches of what it indexes (especially
  `ai-layer.md`, `messaging.md`, `auth.md`, `state-machines/agent-run.md`); ADR 0008 and the ADRs about the AI layer, secrets,
  AgentRun and token budgets (`docs/adr/README.md` index), plus 0031, 0072-0074, 0078, 0086-0093; `docs/domain/domain-model.md`,
  `rule-coverage.md`, `docs/domain/activity.md`; `docs/api/modules/admin.yaml` (GetAiProvider, ConfigureAiProvider, TestAiProvider,
  AiProvider, ConfigureAiProviderRequest, AiProviderTestResult), `docs/api/conventions.md`, `docs/api/coverage.md`; the DECISION
  lines of `docs/orchestration/attachments-activity/status.md`; the code your scope touches and the code it consumes.
- Smallest change; existing tests stay green (unit + the whole Playwright suite, which must still pass WITHOUT the `ai` profile).
- Do not edit files you do not own; list needed changes under "Requests for changes outside owned files". Lead-only (unless your brief
  grants an exception): `EfUnitOfWork.cs`, `TaskPilotDbContext.cs`, `Persistence/Conventions/*`, `*.csproj`, `Directory.*.props`,
  `packages.lock.json`, migrations, `db/init/*`, `Program.cs` and DI files, `AuthServiceCollectionExtensions.cs`, `DemoDataSeeder.cs`,
  `docs/adr/README.md`, `docs/architecture/README.md`, `docs/api/**` after WS0 (later contract changes are requested with exact YAML;
  the lead edits, re-bundles and regenerates the fixture), `web/package.json` + lockfile, `web/next.config.ts`,
  `web/src/app/globals.css` `@theme`, `.github/workflows/ci.yml`.
- Commands that must pass in your worktree: from `src/` `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress),
  `dotnet format TaskPilot.slnx --verify-no-changes`, `dotnet test TaskPilot.slnx -c Release` (live tests skipped unless their env
  var is set); from `web/` (run `npm ci` first if `node_modules` is missing) `npm run lint`, `npm run typecheck`, `npm run build`,
  plus a grep of the web files you touched for raw colours (`#[0-9a-fA-F]{3,8}`, `rgb(`, `hsl(`) and arbitrary Tailwind values
  (`-\[`) with zero hits.
- Lessons from 3.4 (binding): code that only runs against SQL Server or a live HTTP server is not proven by fakes. EF queries must be
  translatable (no ORDER BY / WHERE on value-object members such as `.Value`); multipart/streaming endpoints must be exercised through
  the MVC pipeline, not by calling the action directly; say in your report which paths only a live stack can prove.
- Git: AGENTS.md rules. Write every commit message with the globally installed `caveman-commit` skill (Codex: follow its rules:
  Conventional Commits, imperative, <= 72 chars subject, body only for the why); no agent attribution, no `Co-Authored-By` trailer;
  use the configured git identity. Commit on your worktree's branch only, never push. Small, logical commits.
- Report: your final message AND `docs/orchestration/ai-provider-ollama/ws<N>-report.md` (committed) with the sections Summary -
  Files - Decisions implemented (O-ids / C-ids) - Tests added - Verification (each command, result) - DECISION items - Requests for
  changes outside owned files. Name your branch and last commit. Codex workers also state the Codex version and mode they ran with.
  Then report completion to Orca (`worker_done`) as your dispatch preamble describes, and only then end your turn (never end a turn
  while a command you started is still running).
