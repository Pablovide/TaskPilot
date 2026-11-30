# WS5 - E2E and screenshots (agent: Claude Code)

> Resume note (26/11/2026, M13): `feat/ai-provider-ollama` is merged into `main`; this workstream branches from
> `feat/ai-provider-ollama-verify` (= `main` @ 6496758 + status records). The lead started the stack with these values exported in the
> shell (the repo `.env` predates 3.5a and lacks them, finding L1): `OLLAMA_MODEL=qwen2.5:0.5b`, `Secrets__KeyId=dev-1`,
> `Secrets__EncryptionKey` = the `.env.example` dev placeholder, `RateLimiting__Login__PermitLimit=200`,
> `RateLimiting__Refresh__PermitLimit=600`. `RateLimiting__AiProviderTest__PermitLimit` is the default 5. `Seed__AiProvider` is empty
> (no seeded provider). The lead applies the C14 `e2e-ai` CI job from your report, so name your spec files as below.

Task 3.5a phase 1 of TaskPilot. WS0-WS4 are integrated on `feat/ai-provider-ollama` and the lead has started the compose stack WITH
profile `ai` from a clean state (`OLLAMA_MODEL=qwen2.5:0.5b`, all services healthy, `ollama-pull` exited 0; web http://localhost:3000,
Api http://localhost:8080, Ollama reachable from the api as http://ollama:11434; e2e login and refresh limits raised as before). You
write the E2E coverage of O13 and the screenshots, and you report product bugs instead of hiding them. Work in the worktree Orca gave you.

First read `ws0-report.md` .. `ws4-report.md` (WS4's "UI for WS5" gives the selectors; WS0's message strings and WS2's status codes are
binding), ADRs 0079, 0085, 0093, `web/playwright.config.ts`, `web/e2e/support.ts`, `global-setup.ts` and the existing specs.

## You OWN (exclusive)

- `web/e2e/api-ai-provider.spec.ts`, `web/e2e/admin-ai-provider.spec.ts` (new), `web/e2e/logic.spec.ts` (additions for the timeline
  chip cases WS4 lists), `web/e2e/support.ts` (additive helpers), `docs/orchestration/ai-provider-ollama/screens/**`, ADR 0102,
  `docs/orchestration/ai-provider-ollama/ws5-report.md`.

NOT yours: product code (bugs -> findings + `test.fixme`), `playwright.config.ts`, compose, CI (requests).

## Running

Run Playwright from `web/` with `E2E_MEMBER_PASSWORD` set to the `Seed__DemoPassword` value of the repo `.env`. Do NOT start, stop,
rebuild or `down` the stack (the lead owns it); if it is unhealthy, report NOT RUN. The AI specs must be skippable when the stack runs
WITHOUT the profile (the rest of the suite must stay green without Ollama): skip them with a clear reason when TestAiProvider cannot
reach Ollama at the start (or when an env var such as `E2E_AI=1` is unset: decide and record), so the lead can run the whole suite both
ways. The provider config is a singleton shared by every test: run the AI specs serially (`test.describe.configure({ mode: "serial" })`)
and leave the config in a known state at the end. Earlier screenshots rewritten by a full run are restored with `git restore`.

## Work (O13)

1. **api-ai-provider.spec.ts:** GetAiProvider 404 `Agents.ProviderNotConfigured` before configuring (the clean stack has no config;
   if the seed key created one, record that); member -> 403 on all three; configure Ollama -> 201, again -> 200; GET never contains a key
   (no `apiKey` property, `hasApiKey` false); TestAiProvider ok true with model and latency; wrong model -> ok false with the
   model-not-available message; wrong endpoint (e.g. `http://ollama:9`) -> ok false unreachable, response time bounded (assert under a
   limit you justify from the connect timeout); Commercial (with an apiKey) -> ok false not-supported-yet; rate limit -> 429 after the
   budget (5 per minute by default: order this test last or account for earlier calls; decide). Restore a working Ollama config at the
   end.
2. **admin-ai-provider.spec.ts:** an admin opens Admin -> AI provider, sees "No provider configured yet" (or the seeded state), fills
   Ollama + model + endpoint, saves, tests the connection through the UI and sees the ok message; a wrong model shows the sanitized
   message; keyboard-only path for the form. Screenshots 1440x900 to `docs/orchestration/ai-provider-ollama/screens/`:
   `ai-provider-empty.png`, `ai-provider-saved.png`, `ai-provider-test-ok.png`, `ai-provider-test-failed.png`.
3. **logic.spec.ts:** the timeline chip model/cost cases from WS4's report.
4. **Stability:** the whole suite with the `ai` stack green twice; state the run time of the AI specs (CPU inference).
5. **ADR 0102** (Accepted) or "0102 unused": E2E strategy for the AI provider (serial singleton, skip without Ollama, test model).
   Do not edit `docs/adr/README.md`.

## Acceptance

Both full runs pass (counts and durations), every product bug is a `test.fixme` with a finding, screenshots committed, earlier ones
restored, and the report says how to run the suite with and without the profile.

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
