# WS3 - Compose, Ollama service and docs (agent: Codex)

Task 3.5a phase 1 of TaskPilot. WS0 is merged into `feat/ai-provider-ollama`. You make the `ollama` service usable inside the compose
stack (profile `ai`), add the one-shot model pull, the optional GPU override, the configuration keys of the AI layer and the secrets,
and the developer documentation. You write no C# and no web code. WS1 (adapter), WS2 (secrets + admin backend) and WS4 (admin UI)
work in parallel on disjoint files. Work in the worktree Orca gave you.

First read `docs/orchestration/ai-provider-ollama/contract.md` (O5, O6, O7, O9, O13, C2, C12-C14) and `ws0-report.md`.

## You OWN (exclusive)

- `docker-compose.yml` (the `ollama` service, the new `ollama-pull` service, the AI/secrets environment of `api` and `worker`),
  `docker-compose.gpu.yml` (new), `.env.example`, `docs/dev/running-locally.md`, ADR 0100,
  `docs/orchestration/ai-provider-ollama/ws3-report.md`.

NOT yours: C# (`src/**`), `web/**`, `.github/workflows/ci.yml` (lead, C14: put the exact proposed YAML in your report),
`DemoDataSeeder.cs` (lead, C13), `docs/adr/README.md`.

## Work

1. **ollama service (O6, C2).** Keep `profiles: ["ai"]`; image pinned to `ollama/ollama:0.40.18`; publish the port on
   `127.0.0.1:11434:11434` only (as the other services, never 0.0.0.0); healthcheck that proves the server answers (`ollama list`, or a
   bash `/dev/tcp` HTTP GET of `/api/tags` like the api healthcheck; the image has no curl: check what it has); `start_period` long
   enough for a cold start; the existing named volume `taskpilot-ollama-data` for `/root/.ollama` (the lead pre-pulled
   `qwen2.5:0.5b` into `taskpilot_taskpilot-ollama-data`, created outside compose: if compose warns that the volume "already exists but
   was not created by Docker Compose", decide whether to declare it so compose accepts it silently and record the DECISION).
2. **ollama-pull (O6).** One-shot service, same image and profile, `depends_on: ollama: condition: service_healthy`, entrypoint that runs
   `ollama pull ${OLLAMA_MODEL}` against `OLLAMA_HOST=ollama:11434`, `restart: "no"`, exits 0. `api` and `worker` must NOT depend on
   `ollama` or `ollama-pull` (the default stack without the profile must start exactly as today).
3. **Environment (O5, O6, O7, O9, C12, C13).** `api` and `worker`: `Secrets__EncryptionKey`, `Secrets__KeyId`,
   `Ai__Ollama__RequestTimeoutSeconds`, `Ai__Ollama__ConnectTimeoutSeconds` (with defaults via `${VAR:-default}`), and on `api` only
   `Seed__AiProvider` and `OLLAMA_MODEL` passthrough for the seed (C13; the lead writes the seeder) and
   `RateLimiting__AiProviderTest__PermitLimit` with the default 5. `.env.example`: `OLLAMA_MODEL=qwen2.5:3b`,
   `OLLAMA_TEST_MODEL=qwen2.5:0.5b`, `Seed__AiProvider=` (empty = off), `Secrets__KeyId=dev-1`, `Secrets__EncryptionKey=` a base64
   32-byte DEV placeholder generated freshly and marked "dev only, never use in production" (C12), commented pricing example keys
   (`Ai__Pricing__<model>__InputPerMTokUsd`). Every key with a one-line comment.
4. **GPU override (O6).** `docker-compose.gpu.yml` adding the NVIDIA device reservation (`deploy.resources.reservations.devices`) to
   `ollama` only; never required.
5. **running-locally.md (O6).** Start with AI (`docker compose --profile ai up --build`), GPU variant (`-f docker-compose.yml -f
   docker-compose.gpu.yml`), first-pull time and disk/RAM expectations for `qwen2.5:3b` and `qwen2.5:0.5b` (measure the 0.5b pull if
   you run it), pulling another model (`docker compose --profile ai run --rm ollama-pull` with `OLLAMA_MODEL=...`, or `docker compose
   exec ollama ollama pull ...`), configuring the provider in the admin UI (endpoint `http://ollama:11434`) or by the seed key, wiping
   the model volume, and what happens when Ollama is down (TestAiProvider reports it; the app keeps running).
6. **Checks.** `docker compose config` and `docker compose --profile ai config` pass; with Docker available:
   `OLLAMA_MODEL=qwen2.5:0.5b docker compose --profile ai up -d ollama ollama-pull`, wait until `ollama-pull` exits 0 (record the time),
   `docker compose exec ollama ollama list` shows the model, then `docker compose --profile ai stop ollama` (do NOT `down -v`: the
   volume holds the pre-pulled model). Do not start the other services.
7. **CI proposal (O13, C14).** In your report: the exact YAML for `.github/workflows/ci.yml` (the lead applies it): either the existing
   e2e job with `--profile ai` and `OLLAMA_MODEL: qwen2.5:0.5b`, or a separate `e2e-ai` job (DECISION with the measured pull time),
   keeping the existing e2e job green without Ollama.
8. **ADR 0100** (Accepted): Ollama in the compose stack (profile, pinned image, pull service, models volume, GPU override, CPU default
   model choice). Do not edit `docs/adr/README.md`.

## Acceptance

Both `config` commands pass; the pull check result (or NOT RUN with the reason); the report has the CI YAML proposal and every new key.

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
