# Review 1 fixes - backend (agent: Claude Code)

Task 3.5a, phase 6 cycle 1. Branch from `feat/ai-provider-ollama-verify` (review merged). Read `review1.md` (findings R1-01..R1-15 with
evidence and suggested fixes), `status.md` (M14) and `contract.md`. You fix the BACKEND findings below; the lead fixes web, compose and
docs in parallel (do not touch them). Work in the worktree Orca gave you.

## You OWN

`src/**` (product + tests; the DI/appsettings files too for these fixes), `docs/api/**` (admin.yaml text and schema changes,
conventions table if an error text changes, re-bundle with redocly, regenerate the Api.Tests JSON fixture the way earlier tasks did),
`docs/orchestration/ai-provider-ollama/review1-fix-report.md`.

NOT yours: `web/**`, `docker-compose*.yml`, `.env.example`, `.github/**`, `docs/adr/**`, `docs/architecture/**`, `docs/dev/**` (the
lead edits those; list anything they need under Requests).

## Fix

- **R1-01** Endpoint: refuse non-empty user-info, query and fragment with `Agents.EndpointInvalid` (domain `AiProviderConfig`
  validation; update the error/description text in admin.yaml and the conventions table if the message changes; tell the lead the new
  message so the UI validator matches). Name the Ollama named `HttpClient` without the URI (e.g. a short hash of the endpoint, with a
  name-to-URI map or equivalent for the base address) and set the log level of the `System.Net.Http.HttpClient.taskpilot-ollama*`
  categories to Warning in the Api and Worker logging config. Add a test that captures logs and proves the endpoint is not logged.
- **R1-02** `AllowAutoRedirect = false` on the Ollama handler; a 3xx maps to `Llm.ProviderUnavailable` (unreachable message). Wire test
  (307 and 302 not followed). The lead writes the ADR 0099 residual-risk paragraph.
- **R1-03** `apiKey`: printable ASCII only (0x21-0x7E), max stays 2000: 400 with `errors.apiKey` (DTO validation and `admin.yaml`
  `pattern`). HTTP tests at 2000 ASCII (200/201) and non-ASCII (400). Make sure no stored value can exceed the column.
- **R1-04** Refuse the committed `.env.example` placeholder key (`lGlTK3BNNt0cOqZX2CYGlD6B7Go/VbIo6fe5x4nBl5Y=`) outside Development,
  with the same fail-fast style and a message that says to generate a key (never echo the key). Unit test. The lead passes
  `ASPNETCORE_ENVIRONMENT` to the compose worker.
- **R1-08** Ollama "invalid model name" errors map to `ModelNotAvailable`; an untyped `OllamaException` where the server answered maps to
  the generic failure, not "unreachable" (decide the exact class, record DECISION). Tests.
- **R1-09** Schema violations never contain a property name sent by the model: report the parent path with "an undeclared property is
  not allowed."; check the binder fallback path too. Test with a secret-looking property name.
- **R1-10** Refuse control characters in `model` (and endpoint) with a validation error (reuse `Agents.ModelRequired` or add a code;
  decide; contract + test).
- **R1-14** Endpoint round-trips as typed (trimmed `OriginalString` or `AbsoluteUri`; decide), persisted and returned; test an escaped
  path.

## Commands that must pass

From `src/`: `dotnet build TaskPilot.slnx -c Release` (0 warnings, never suppress), `dotnet format TaskPilot.slnx --verify-no-changes`,
`dotnet test TaskPilot.slnx -c Release`. Redocly lint/bundle with no diff after your bundle; fixture up to date. If the compose stack is
running, do NOT start, stop, rebuild or down it (the lead owns it).

## Report

`review1-fix-report.md` (committed): per finding what changed, files, tests, DECISIONs, Verification (each command, result), Requests for
the lead (UI validator message, docs lines). Then `worker_done`.

## Autonomy

Pablo is NOT available: never ask, never use Orca `ask`, never prompt; decide and record DECISION lines. Never push, never force, never
rewrite history, never add packages, never commit secrets. Git: AGENTS.md rules, caveman-commit skill, no agent attribution, no
`Co-Authored-By`. Commit on your branch only. If something cannot be done, mark it NOT RUN / FAILED with the reason and finish the rest.
