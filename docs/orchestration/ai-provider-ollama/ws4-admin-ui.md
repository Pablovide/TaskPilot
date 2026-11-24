# WS4 - Admin UI: AI provider tab, timeline model/cost (agent: Claude Code)

Task 3.5a phase 1 of TaskPilot. WS0 is merged into `feat/ai-provider-ollama`: `docs/api/modules/admin.yaml` (bundled in
`docs/api/dist/`) defines GetAiProvider, ConfigureAiProvider, TestAiProvider with their errors and the fixed TestAiProvider message
strings, and `ActivityEntry` gained `model` / `estimatedCostUsd`. WS2 implements the backend in parallel (not in your tree yet): build
against the contract; you cannot run the API. The lead merges your branch with the integrated branch before integrating. Work in the
worktree Orca gave you.

First read `ws0-report.md` ("API for WS1/WS2/WS4"), ADR 0078 (code-only admin UI), `docs/ui-design-system.md`,
`docs/design/components.md`, the existing admin page and tabs (`web/src/app/(app)/admin/page.tsx`, `web/src/components/admin/**`).

## You OWN (exclusive)

- `web/src/app/(app)/admin/page.tsx` (enable the "AI provider" tab), `web/src/components/admin/**` (new `AiProviderTab.tsx` and any
  small pieces), `web/src/components/common/**` additions only if a primitive is missing, `web/src/lib/api/**` (types, request
  functions with the operationId in a trailing comment, hooks, query keys), `web/src/lib/activity.ts` and
  `web/src/components/task/ActivityTimeline.tsx` (model / cost on the chip, C15), `docs/design/components.md` rows, ADR 0101,
  `docs/orchestration/ai-provider-ollama/ws4-report.md`.

NOT yours: `web/e2e/**` (WS5), `src/**`, `docs/api/**`, `web/package.json`, `next.config.ts`, `globals.css @theme` (request tokens).

## Work

1. **API client.** `getAiProvider` (404 `Agents.ProviderNotConfigured` -> `null`, not an error), `configureAiProvider` (PUT; returns the
   provider and whether it was created), `testAiProvider` (POST; the result object; 429 mapped through `describeWriteError` /
   `toProblemView`); hooks with an admin query key; Configure invalidates the provider query; Test is a mutation (never cached).
2. **AI provider tab (O10, C16, C17).** Form with the existing components: provider kind (radio or Select: Ollama enabled, Commercial
   visible but disabled with "Available in a later iteration"), model (text input, hint with examples `qwen2.5:3b`, `qwen2.5:0.5b`,
   `llama3.2:3b`), endpoint (prefilled `http://ollama:11434` for Ollama, validated as absolute http/https client-side with the same
   message as the server's `Agents.EndpointInvalid`), max tokens per run (number, > 0), API key field hidden for Ollama (when the
   Commercial path is enabled later: write-only with "A key is stored" state from `hasApiKey`; build it behind the kind so phase 2 only
   flips the option). States: loading, "No provider configured yet" (404), saved (updated by / at), Save -> ConfigureAiProvider with a
   success message in the shared StatusMessage region, field errors via `toProblemView`. "Test connection" (enabled only when a
   configuration is saved; it tests the SAVED config, say so in a hint): busy state with an explanation that a local model can take up
   to a minute, result inline in a `role="status"` / `aria-live="polite"` region: ok -> "Connected to <model> in <n> ms"; failure ->
   the server's sanitized `message`; 429 -> the problem title. Keyboard operable, labels on every field, tokens only.
3. **Timeline chip (O9).** When an activity entry has `model` and/or `estimatedCostUsd`, the chip of 3.4 shows them (e.g. "qwen2.5:3b ·
   1.2k tokens · $0.0000" or "· local" when the cost is 0: decide and record) and `lib/activity.ts` keeps parsing tolerant (absent ->
   nothing). Logic cases for WS5 in the report.
4. **Docs.** `docs/design/components.md` rows (code-only per ADR 0078); ADR 0101 (Accepted) admin AI provider tab (states, test
   semantics, why no model listing). Do not edit `docs/adr/README.md`.

## Acceptance

Lint, typecheck, build pass; zero raw colours / arbitrary values in touched files; existing admin tabs unchanged; the report has a
**UI for WS5** section: every accessible name, role, heading, button text, hint, live-region message and the states WS5 must
screenshot (empty, saved, test ok, test failed).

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
