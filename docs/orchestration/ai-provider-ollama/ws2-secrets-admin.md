# WS2 - Secrets and admin backend (agent: Claude Code)

Task 3.5a phase 1 of TaskPilot. WS0 is merged into `feat/ai-provider-ollama` (new `Llm.*` / `Agents.ProviderNotConfigured` errors,
failure metadata, `ILlmPricing` port, TestAiProvider message constants, contract for the three admin operations). You implement the
AES-GCM `ISecretProtector`, the pricing implementation, the admin AI application services and the three controller actions with the
TestAiProvider limiter. WS1 builds the `ILlmClient` / `ILlmClientFactory` adapter in parallel: you call ONLY the Domain ports
(`ILlmClientFactory`, `ILlmClient`), never WS1's classes, so you can test with fakes. Work in the worktree Orca gave you.

First read `docs/orchestration/ai-provider-ollama/ws0-report.md` ("API for WS1/WS2/WS4" is binding).

## You OWN (exclusive)

- `src/TaskPilot.Infrastructure.Impl/Secrets/**` (new): `AesGcmSecretProtector`, `SecretsOptions` (`Secrets:EncryptionKey` base64 32
  bytes, `Secrets:KeyId`), startup validation; `src/TaskPilot.Infrastructure.Impl/Ai/Pricing/**` (new, config-backed `ILlmPricing`:
  `Ai:Pricing:<model>:InputPerMTokUsd` / `OutputPerMTokUsd`, Ollama always 0, unknown model -> null). Their registration: a small
  extension you add and ONE call to it in `InfrastructureServiceCollectionExtensions.cs` (WS1 adds its own call: keep your edit to
  one line so the merge is trivial).
- `src/TaskPilot.Domain.Impl/Agents/Providers/**` (new): `AiProviderCommands` / `AiProviderQueries` (or one service) for Get,
  Configure, Test; their registration lines in `DomainServiceCollectionExtensions.cs` (C11).
- `src/TaskPilot.Api/Controllers/Admin/AiProviderController.cs`, `src/TaskPilot.Api/Contracts/Admin/**` AI DTOs and mappings, and
  exactly ONE limiter policy (+ name constant) in `AuthServiceCollectionExtensions.cs` / `AuthPolicies` (C11).
- Tests: new files under `src/TaskPilot.Domain.Tests/Agents/Providers/**` and `src/TaskPilot.Api.Tests/**` (protector, pricing,
  controller/HTTP mapping, limiter).
- ADR 0099, `docs/orchestration/ai-provider-ollama/ws2-report.md`.

NOT yours: Domain.Contracts (request), `Infrastructure.Impl/Ai/**` except `Ai/Pricing/**` (WS1), compose/.env (WS3), web (WS4),
the seeder (lead, C13), `docs/api/**` (request exact YAML).

## Work

1. **Protector (O7, C12).** AES-GCM, 256-bit key, random 96-bit nonce per call (`RandomNumberGenerator`), 128-bit tag, format
   `v1:<keyId>:<base64 nonce>:<base64 ciphertext+tag>` inside `EncryptedSecret`; `Unprotect` with an unknown key id, a tampered value
   or a malformed string -> a Result failure (add nothing to Domain.Contracts; if no suitable error exists, request one), never an
   exception message containing the value. Key required outside Development (fail fast at startup with a message naming the setting,
   not the value); Development without a key generates an ephemeral one and logs a Warning. Tests: round trip, distinct nonces for
   the same plaintext, tamper (ciphertext, tag, nonce) detected, wrong key id, wrong key, malformed formats, no plaintext in
   `ToString()` / exception / log output.
2. **Admin services (O8).** Get: `Agents.ProviderNotConfigured` when the repository returns null, else a read model without the key
   (`hasApiKey`). Configure: Admin only (domain also checks), map request -> `AiProviderConfig.Configure` (first time, 201) or
   `Update` (200); `apiKey` given -> `Protect` BEFORE the domain; omitted -> keep the stored key; Commercial with no stored or given key
   -> `Agents.ApiKeyRequired`; save through the unit of work (the `AiProviderConfigChanged` event is dispatched by the 3.4 dispatcher;
   WS1's handler clears the client cache). Test: load the config (404-style when missing), build a tiny `LlmRequest` (fixed system
   prompt + user message asking for `{ "ok": true }`, one-property schema built with WS0's catalogue/exporter or a hand-written schema
   string validated by WS0's validator: decide), `MaxOutputTokens` 16, temperature 0, 60 s cap (linked token), measure latency with a
   `TimeProvider`/`Stopwatch` (decide; tests must be deterministic), map every failure class to WS0's message constants (C8),
   `ProviderNotSupportedYet` for Commercial; never leak exception text, endpoint or body. Tests for every branch.
3. **Controller (O8, O11).** Replace the three 501 actions: thin, Administrator policy (as today), `now` from `TimeProvider`,
   `ToActionResult` helpers, 201 + Location vs 200 on Configure, Test rate limited with your new policy (per admin user, 5 per minute,
   configurable like the other limiters: `RateLimiting:AiProviderTest:PermitLimit`), 429 problem as the others. `ProducesResponseType`
   exactly as admin.yaml after WS0 (no 501). Authorization parity and runtime-vs-contract parity tests must stay green.
4. **Pricing (O9).** Config-backed `ILlmPricing`; Ollama -> 0; unknown commercial model -> null; cost = in/1e6*inPrice +
   out/1e6*outPrice rounded to 6 decimals. Tests.
5. **ADR 0099** (Accepted): secret protection (AES-GCM format, key handling, rotation by key id) and the admin AI operations (test
   semantics, limiter). Do not edit `docs/adr/README.md`.

## Acceptance

All backend commands green; the three operations answer for real (verified through the MVC pipeline in an Api test where the harness
allows, otherwise list them as "live stack only" for WS5); the report lists the runtime status codes per operation, the config keys,
and any contract change needed (exact YAML) under requests.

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
