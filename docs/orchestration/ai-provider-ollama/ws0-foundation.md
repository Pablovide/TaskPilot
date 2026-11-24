# WS0 - Foundation: ports, schemas, validator, R12 fields, contract (agent: Claude Code)

Task 3.5a phase 1 of TaskPilot ("AI provider layer: abstraction + local Ollama provider"). You build what WS1 (Ollama adapter), WS2
(secrets + admin backend), WS3 (compose + docs) and WS4 (admin UI) consume in parallel right after you: the provider-neutral port
adjustments, the output-schema catalogue with golden files, the strict JSON options and schema validator, the R12 activity fields, every
contract change of the task and the ai-layer.md rewrite. You build no adapter, no admin service, no controller action and no screen.
Work in the worktree Orca gave you (branched from `feat/ai-provider-ollama`, which already has the O12 packages in
Infrastructure.Impl only).

## You OWN (exclusive)

- `src/TaskPilot.Domain.Contracts/**` (Agents/Llm: errors, completion/failure types, `ILlmPricing`, the new `Schemas/` folder with
  `LlmJson`, the schema catalogue and the validator (C4); Agents: `AgentErrors.ProviderNotConfigured`; a constants class for the
  TestAiProvider messages (C8); Tasks/Activity: `ActivityEntry` Model/EstimatedCostUsd (C9); Tasks/Queries read model fields).
- `src/TaskPilot.Infrastructure.Impl/Persistence/Configurations/Tasks/ActivityEntryConfiguration.cs`, the activity mapping in
  `Queries/TaskReadStore.cs` (only the two new fields), `src/TaskPilot.Api/Contracts/Tasks/ActivityEntryDto.cs` + its mapping.
- Tests: `src/TaskPilot.Domain.Tests/**` for all of the above (new files; fix existing ones your changes break), including the golden
  file test and a dependency-convention test that no Domain assembly references `Microsoft.Extensions.AI*` or `OllamaSharp`.
- `docs/architecture/ai-schemas/*.schema.json` (golden files), `docs/architecture/ai-layer.md`, `docs/api/**` (admin.yaml, tasks.yaml,
  components, conventions.md error table, dist bundle) and `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`, ADRs 0094-0096,
  `docs/orchestration/ai-provider-ollama/ws0-report.md`.

NOT yours: `Infrastructure.Impl/Ai/**` (WS1), the protector, admin services, controllers, pricing implementation (WS2), compose/.env
(WS3), `web/**` (WS4), migrations and `db/init/*` (lead, C9), `docs/api/coverage.md` (lead).

## Work

1. **Errors and failure metadata (O3, C6, C7).** Add `Llm.ModelNotAvailable`, `Llm.ContextTooLarge`, `Llm.ProviderNotSupportedYet`
   (message of O1), `Agents.ProviderNotConfigured` (NotFound). Pick the provider-neutral way the raw text of an `Llm.InvalidOutput`
   reaches the caller (C6; e.g. `Result<LlmCompletion<T>>` plus an `LlmFailure` record exposed by a new result type, or a failure
   record carried in the error); `ILlmClient` may change shape (no caller exists). One unit test per new error, tests for the failure
   type. `LlmCompletion<T>` gains `bool UsageEstimated = false` (C5).
2. **Pricing port (O9).** `ILlmPricing` in Domain.Contracts (provider-neutral: given provider kind, model name and `TokenUsage`,
   return an estimated USD cost or null when unknown; Ollama always 0 is an implementation rule WS2 enforces; document it).
3. **JSON options, schemas, validator (O3, O4, C4).** In `Domain.Contracts/Agents/Llm/Schemas/`: `LlmJson.Options` (C4 list; a
   converter so `Score` is a plain integer and validated through `Score.Create`; enums as camelCase strings; decide flags enums such as
   `ReviewFindingKinds`: an array of camelCase names is clearest for a model, record it); `LlmOutputSchemas` static catalogue that
   generates each of the six schemas ONCE with `JsonSchemaExporter` + a transform (non-nullable properties required, objects closed with
   `additionalProperties: false`, the `Score` and flags representations matching the converters) and exposes
   `LlmOutputSchema For<T>()`; a validator for the O3 subset (type, properties, required, enum, items, nullable, additionalProperties
   false) that returns the first violation path, used by WS1 after parsing (or on the raw JSON element before binding: decide and
   document; both must reject an extra property). Tests: round-trip of a valid instance of each contract through the options and the
   validator; required missing, enum invalid, nested object, array items, nullable null, extra property refused, wrong type.
   Golden files: a test writes/compares `docs/architecture/ai-schemas/<name>.schema.json` (stable formatting; on mismatch the test fails
   and prints how to regenerate, e.g. an env var `TASKPILOT_UPDATE_GOLDEN=1`).
4. **SDK isolation test (O2).** A convention test: no referenced assembly of Domain.Contracts / Domain.Impl is `Microsoft.Extensions.AI*`
   or `OllamaSharp`.
5. **R12 activity fields (O9, C9).** `ActivityEntry` gains nullable `Model` (max 200) and `EstimatedCostUsd` (>= 0) through a factory
   overload (existing `Create` unchanged for the 3.4 handlers); EF configuration (`nvarchar(200)` NULL, `decimal(18,6)` NULL, check
   constraint cost >= 0 if the conventions add checks; the lead writes the migration); read model + TaskReadStore mapping +
   `ActivityEntryDto` + contract fields (nullable, additive). Tests for the factory validation.
6. **TestAiProvider messages (C8).** A constants class with the exact sanitized strings (unreachable, model not available, invalid
   output, rate limited, not supported yet, generic); the same strings listed in admin.yaml's `AiProviderTestResult.message`
   description.
7. **Contract (O11).** admin.yaml: `GetAiProvider` 404 `Agents.ProviderNotConfigured`; `ConfigureAiProvider` 201/200 semantics and
   errors (ApiKeyRequired, EndpointRequired, EndpointInvalid, ModelRequired, MaxTokensInvalid) as the domain has them; `TestAiProvider`
   429 (new limiter, describe it: per admin, 5 per minute) and the message list; examples valid. tasks.yaml `ActivityEntry` `model`,
   `estimatedCostUsd` (nullable). Conventions error table rows for the new codes. Re-bundle (`docs/api/README.md`: `npx
   @redocly/cli@latest lint docs/api/openapi.yaml`, `bundle ... -o docs/api/dist/openapi.bundled.yaml`, and the JSON fixture with
   `--ext json` copied to `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`); lint 0 errors 0 warnings; every test green.
   Runtime parity: you change ActivityEntryDto so its runtime schema matches; the three AI operations keep their current runtime
   declarations until WS2 (state in the report which status codes WS2 must declare).
8. **ai-layer.md (O11).** Replace "Infrastructure adapter plan" with the design as it will be built (the adapter flow over MEAI, the
   factory and cache, the O3 error table, the O4 schema rule, C4 placement, C5, C6), resolve the "Open vendor question" as "Anthropic
   API, phase 2 of 3.5a (Pablo, 24/11/2026)". Keep the retry-loop section (3.6 owns it).
9. **ADRs (Accepted).** 0094 provider-neutral LLM client contract (one attempt, failure metadata, error mapping, cancellation);
   0095 structured output schemas (exporter + transform, golden files, strict options, validator, placement); 0096 R12 activity model
   and cost + pricing port (or "unused" in the report). Do not edit `docs/adr/README.md`.

## Acceptance

All backend commands green; redocly lint 0/0; bundle and fixture regenerated; the report has an **API for WS1/WS2/WS4** section with
every new or changed signature (errors, failure type, `LlmCompletion`, `ILlmPricing`, `LlmJson`, `LlmOutputSchemas`, validator,
`ActivityEntry` overload, message constants) and the exact contract field names and message strings. That section is binding.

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
