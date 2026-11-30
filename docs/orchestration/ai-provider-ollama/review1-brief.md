# Review 1 - Cross-review of task 3.5a phase 1 (agent: Claude Code, READ-ONLY on product code)

You review `feat/ai-provider-ollama-verify` (= `main` @ 6496758 with WS0-WS5 of 3.5a integrated, see `status.md`). You change NO
product file: you write `docs/orchestration/ai-provider-ollama/review1.md` (and may add throwaway probe scripts OUTSIDE the repo).
The compose stack is running from this tree WITH profile `ai` (web http://localhost:3000, Api http://localhost:8080, Ollama
`qwen2.5:0.5b` reachable from the api as http://ollama:11434, clean volumes, login limit 200, refresh limit 600). Admin credentials and
`Seed__DemoPassword` are in the repo `.env`; the encryption key in use is the `.env.example` dev placeholder (exported in the shell, see
`status.md` L1). Do NOT start, stop, rebuild or `down` the stack. Work in the worktree Orca gave you.

Read first: `contract.md` (O1-O13 + C1-C18), `status.md` (all DECISION lines and findings), the six `ws<N>-report.md`, ADRs 0094-0102,
`docs/architecture/ai-layer.md`, `docs/dev/running-locally.md`, `docs/api/modules/admin.yaml`.

## What to review (each finding: id R1-NN, severity high/med/low, evidence (file:line, command + output, screenshot), concrete fix)

a. **Code vs contract and ADRs.** Every O-item and C-item implemented as written or with a recorded DECISION. `ILlmClient` makes exactly
   one provider attempt per call (O3); schema validation before binding; strict JSON; the six golden schemas match the output records;
   Infrastructure.Impl is the only project referencing Microsoft.Extensions.AI / OllamaSharp (grep the csproj files and lock files);
   Domain projects stay provider-neutral (ADR 0066).
b. **Security.** AES-GCM protector: random 12-byte nonce per value, tag checked, key id in the envelope, retired keys, fail-fast outside
   Development, ephemeral key + warning in Development. The API key never appears in a response (GET, PUT, test), a log line
   (`docker compose logs api worker` after configuring a Commercial config with a recognisable fake key), an exception message or a
   ProblemDetails body. Endpoint handling: what can an administrator make the api connect to (scheme check, `file:`, credentials in the
   URL, redirects); record the residual risk if it is "admin-trusted by design". TestAiProvider rate limit per admin (429 + Retry-After)
   and bounded latency for unreachable endpoints. Every admin operation is admin-only (member 403, anonymous 401).
c. **Robustness.** Ollama down mid-run (`docker compose stop` is NOT allowed: reason from the code and the WS1 live results), timeout
   classes mapped to the fixed messages, lost-save race (409 after three retries), Commercial -> not supported yet. The api and worker
   start without the `ai` profile and the rest of the app works (WS5's run without the profile is the evidence).
d. **UI.** `screens/*.png` against the admin wireframe / design-system docs (Figma MCP: try it; if only `authenticate` is exposed,
   record NOT RUN); keyboard walk of the AI provider tab (Playwright scripts OUTSIDE the repo or a temporary spec you delete); live
   region messages; raw-colour / arbitrary-value grep over `web/src`; the timeline model/cost chip.
e. **Docs vs code.** ai-layer.md, running-locally.md (AI profile, keys, model pull, wiping the volume, the L1 upgrade case), .env.example
   vs the options classes, coverage.md, conventions error table vs `LlmErrors` / agent errors, ADR index rows 0094-0102, CI job.

## Output

`review1.md`: a summary line (counts by severity), the findings table, then the probe log (each request and response status). Commit it
on your branch (caveman-commit skill, no attribution, no Co-Authored-By), then `worker_done`.

## Autonomy

Pablo is NOT available: never ask, never use Orca `ask`, never prompt for permission; decide and record. Never push, never force, never
rewrite history, never touch Docker beyond read-only `docker compose logs` / `docker compose ps` / `docker compose exec ... cat|ls`,
never commit secrets, never add packages. If a check cannot be done, write NOT RUN with the reason and continue.
