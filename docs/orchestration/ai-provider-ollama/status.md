# AI provider (Ollama) orchestration status (task 3.5a, phase 1)

Lead: Claude Code on `feat/ai-provider-ollama`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (O1-O13 verbatim + lead amendments C1-C18).

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build TaskPilot.slnx -c Release` 0 warnings; `dotnet format --verify-no-changes` clean; `dotnet test` 1355 Domain + 225 Api = 1580 passed; web `lint` / `typecheck` / `build` pass; implemented operations 43/64; Playwright 170/170 (3.4 final, clean stack) |
| Orca CLI | 1.4.261, runtime reachable |
| Docker | CLI 20.10.22, server 20.10.22 (daemon was stopped, started by the lead); runtimes `runc` only: no GPU exposed to Docker (CPU inference) |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 |
| Codex | probe OK: Codex CLI 0.161.0, approval `never`, sandbox `danger-full-access`, `dotnet --version` and the Release build ran (0 warnings); commit 9a5335d on its scratch branch with the configured identity and no attribution (M2) |
| Packages (O12) | Microsoft.Extensions.AI 10.11.1, Microsoft.Extensions.AI.Abstractions 10.11.1, OllamaSharp 5.5.2, Microsoft.Extensions.Http 10.0.13; Infrastructure.Impl only (c27ed48, M1) |
| Ollama | image `ollama/ollama:0.40.18`; `qwen2.5:0.5b` pre-pulled into `taskpilot_taskpilot-ollama-data` (397 MB, `ollama list` OK; temporary container stopped) |
| Base | `feat/ai-provider-ollama` from `main` @ dd7c718 (3.4 merged, PR #12) |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Foundation | Claude Code | Claude-only in the prompt; on the critical path |
| WS1 Ollama adapter | Claude Code | Claude-only in the prompt |
| WS2 Secrets + admin backend | Claude Code | allowed for Codex, kept on Claude Code: security-critical (AES-GCM, key handling) and it touches two shared DI files (M3) |
| WS3 Compose + docs | Codex | allowed for Codex; independent files (compose, .env.example, docs), no C#, no shared DI; runs in parallel with WS1/WS2/WS4 so the four phase-3 streams do not wait on one agent's capacity (M3) |
| WS4 Admin UI | Claude Code | Claude-only in the prompt |
| WS5 E2E + screenshots | Claude Code | Claude-only in the prompt |
| review1 | Claude Code | prompt: Claude Code reviewer |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, Codex probe, packages, Ollama pre-pull, contract, status, 6 briefs) | done |
| 2 | Dispatch WS0; integrate; O9 migration; checks | done: WS0 merged d3b7d30; migration `ActivityModelAndCost` (M10) |
| 3 | Dispatch WS1-WS4 in parallel; integrate WS1, WS2, WS3, WS4 | done: WS1 a6e77f1, WS2 2a2418d, WS3 f488903 (+ lead fix 459e367), WS4 6a24b45; seed af98041, 409 contract 99f6ef0 |
| 4 | Lead changes (ADR index, coverage.md, parity, overview.md, SDK grep) | done: 9475c09 (recorded afterwards, M12) |
| 5 | Dispatch WS5 against the compose stack with profile `ai`; integrate | done: WS5 merged b87d6fb; F1-F3 fixed, C14 CI job, ADR 0102 indexed (M14) |
| 6 | Cross-review (max 2 cycles) | done: 1 cycle, 15 findings (0 high, 7 med, 8 low), all fixed (M15) |
| 7 | Verification + final summary | done (M16, final summary below) |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| codex-probe | Codex | task_a19eb965be3b | ctx_24c64c5c5247 | `~/orca/workspaces/TaskPilot/ai-provider-codex-probe` (scratch, base `scratch/codex-probe`) |
| 0 | Claude Code | task_42a14a73aadc | ctx_6ebef3feef6a | `~/orca/workspaces/TaskPilot/feat-ai-provider-ollama-ws0` (run_abd04012c1e4) |
| 1 | Claude Code | task_976f3f201ee8 | ctx_66ee7f70a2e1 | `~/orca/workspaces/TaskPilot/feat-ai-provider-ollama-ws1` (from 8932d7d) |
| 2 | Claude Code | task_949128369866 | ctx_6bdefc6e80b4 | `~/orca/workspaces/TaskPilot/feat-ai-provider-ollama-ws2` (from 8932d7d) |
| 3 | Codex | task_5e340a9d3685 | ctx_f0d1e746e489 | `~/orca/workspaces/TaskPilot/feat-ai-provider-ollama-ws3` (from 8932d7d) |
| 4 | Claude Code | task_afaca2ad79be | ctx_fca68cec2e20 | `~/orca/workspaces/TaskPilot/feat-ai-provider-ollama-ws4` (from 8932d7d) |
| 5 | Claude Code | task_660e05c944f3 | ctx_fc46630e073a | `~/orca/workspaces/TaskPilot/feat-ai-provider-ollama-ws5` (from 0106535, stack `--profile ai` healthy, qwen2.5:0.5b) |
| review1-fix | Claude Code | task_1514256a4dc4 | ctx_f67927784e53 | `~/orca/workspaces/TaskPilot/feat-ai-provider-ollama-review1-fix` (backend findings) |
| review1 | Claude Code | task_707565fb3d0c | ctx_8bd709fad3fc | `~/orca/workspaces/TaskPilot/feat-ai-provider-ollama-review1` (from a8bc222) |

## DECISION lines (lead)

- DECISION M1 (O12, C1): Microsoft.Extensions.AI and .Abstractions 10.11.1, not the newest 11.0.1: on net10.0, MEAI 11 depends on
  `Microsoft.Extensions.*` and `System.Text.Json` 11.0.0, which would drag the .NET 11 package line into a .NET 10 app with transitive
  pinning on; 10.11.1 depends on exactly the 10.0.13 line already pinned. OllamaSharp 5.5.2 (latest) needs MEAI >= 10.8.0.
  `Microsoft.Extensions.Http` 10.0.13 added because Infrastructure.Impl (no ASP.NET shared framework) had no `IHttpClientFactory`.
  Only Infrastructure.Impl references them; the Domain lock files changed only in line endings. Restore + Release build 0 warnings.
- DECISION M2 (section 0): the Codex probe succeeded, unlike tasks 2.5-3.4 ("Codex terminals cannot start processes"): Codex CLI
  0.161.0 ran `dotnet` with approval `never` and sandbox `danger-full-access` and committed with the configured identity. Codex is
  available for the workstreams the prompt allows.
- DECISION M3 (agents): WS3 goes to Codex, WS2 stays with Claude Code. Why: no workstream marked "Claude Code or Codex" shortens the
  critical path (WS1 is the long pole; all four phase-3 streams run in parallel anyway), so the choice is about risk: WS3 is
  self-contained (compose, .env.example, running-locally.md, no C#) and is the safest first real Codex assignment; WS2 holds the
  AES-GCM protector and edits two shared DI/limiter files. Rejected: both to Codex (security code from a first-time agent on this repo),
  none to Codex (the prompt asks to use it when available).
- DECISION M4 (C2): the Ollama image is pinned to 0.40.18 (latest stable on 24/11/2026). The lead pulls the image and `qwen2.5:0.5b`
  into `taskpilot_taskpilot-ollama-data` with a temporary container outside compose (done: image pulled, model 397 MB listed); compose may warn that the
  volume was not created by it (WS3 decides how to declare it).
- DECISION M5 (C4): schema catalogue, strict `LlmJson` options and the validator live in `Domain.Contracts/Agents/Llm/Schemas/`
  (System.Text.Json only): Infrastructure.Impl references only Domain.Contracts, and the 3.6 stages in Domain.Impl need the same
  schemas, so Domain.Contracts is the only project both can see. Rejected: duplicating the options in Infrastructure (parse/schema
  drift), adding a Domain.Impl reference to Infrastructure (breaks ADR 0066).
- DECISION M6 (C5): `TokenUsage` keeps its shape (persisted in AgentRun and ActivityEntry); `LlmCompletion` carries `UsageEstimated`.
- DECISION M7 (C11): WS2 may add its service registrations and exactly one limiter policy to the lead-only DI/limiter files (as 3.4
  M5); WS1 may add one registration call to `AddInfrastructure`; WS2 likewise one call for its protector/pricing extension.
- DECISION M8 (C13, C14): the AI seed key and the ci.yml change are applied by the lead (lead-only files) from WS3's report.
- DECISION M9 (C18): ADR ranges unchanged (0093 last taken).
- Probe cleanup: its Orca worktree removed and `scratch/codex-probe` deleted (both created by the lead); branch `Pablovide/ai-provider-codex-probe` (commit 9a5335d, unmerged) kept: deleting it needs a forced delete, which the safety limits forbid.
- DECISION M10: WS0 integrated (d3b7d30, no conflicts). Accepted all its DECISIONs: `ILlmClient` returns a new `LlmResult<T>` with an
  `LlmFailure` (raw text, usage and model kept on failures) instead of `Result<LlmCompletion<T>>` (a `DomainError` cannot carry them;
  changing the shared `Result` touches every module); a 7th catalogue entry `ConnectionProbeOutput` for TestAiProvider (golden-filed,
  no hand-written schema); validation on the raw `JsonElement` before binding, then strict binding as a second guard (both refuse an
  extra property); `LlmOutputParser` so parse, validate and bind cannot be wired in the wrong order; flags enums as arrays of camelCase
  names; no markdown-fence stripping (strict, the 3.6 retry handles it); `model` / `estimatedCostUsd` required-and-nullable in the
  contract like `tokenUsage`; admin.yaml already had no 501 (only the runtime declares it: WS2). Lead migration
  `ActivityModelAndCost` (Model nvarchar(200) NULL, EstimatedCostUsd decimal(18,6) NULL, CK >= 0), formatted, snapshot updated;
  `db/init/010-schema.sql` regenerated idempotent (BOM/CRLF stripped); applied by db-init on a clean SQL Server and re-run once more
  without error; the columns and the constraint read back as expected; `schema.md` row updated. Checks: build 0 warnings, format clean,
  1448 Domain + 225 Api pass. Note: `docker compose down -v` WITHOUT the `ai` profile keeps the pre-pulled model volume (verified).
- WS4 finished first (379cde9), WS3 (Codex) second (61a0c13); both held until WS1 and WS2 are in (merge order WS1, WS2, WS3, WS4).
  WS4 DECISIONs accepted (cost 0 shows "local"; Commercial behind one constant; empty key not sent; Test enabled with unsaved edits,
  the hint says it tests the saved config); `updatedBy` shown as a raw id is left for review 1. WS3 DECISIONs: separate `e2e-ai` CI job
  accepted; the `external: true` model volume NOT accepted (a clean machine or CI fails the `ai` profile until a manual
  `docker volume create`): the lead reverts it to a compose-managed named volume at integration (the existing pre-pulled volume has the
  same name, so compose reuses it; the "not created by compose" warning on this one machine is acceptable). WS3's pricing example keys
  (`Ai__Pricing__qwen2.5:3b__...`) cannot work: `:` is the configuration separator and Ollama model names contain it; WS2 told to bind
  pricing as a list (`Ai__Pricing__Models__<n>__Model/InputPerMTokUsd/OutputPerMTokUsd`); the lead fixes `.env.example`.
- DECISION M11: WS1 integrated (a6e77f1, no conflicts). Live run (qwen2.5:0.5b, CPU, Ollama 0.40.18): 9/9 (six contracts, probe,
  unknown model -> `Llm.ModelNotAvailable`, unreachable -> `Llm.ProviderUnavailable` in ~2 s). Evaluation note: with a vague prompt the
  0.5b model loops inside the free-form `patch` string until `num_predict` and ends `Llm.InvalidOutput`. Accepted DECISIONs: no prompt
  or output logging at all (the adapter has no hosting environment; 3.6 owns run logging); zero token counts treated as missing and
  estimated (Ollama omits `prompt_eval_count` for cached prompts); any 404 = `ModelNotAvailable`; message fallback only for untyped
  `OllamaException`; adapter types public (no `InternalsVisibleTo`; the lead keeps them public rather than editing the csproj only for
  visibility); bad endpoint/model -> a failing client with `Llm.InvalidRequest`; the Worker never reuses a stale client (cache key has
  endpoint and model). WS1 ran ollama with `-p taskpilot` and a pinned-image override because its worktree compose still said `latest`.
  Checks: build 0 warnings, format clean, 1448 Domain + 285 Api pass (9 live skipped).
- DECISION M12 (record gap): phases 3 and 4 were completed in git (merges above, 9475c09 ADR index 0094-0101 / coverage / overview)
  and `feat/ai-provider-ollama` was merged into `main` by PR #13 (6496758) before phases 5-7 ran and before this file was updated.
  Recorded here from the git history; WS2-WS4 DECISIONs as in their reports (pricing as a list, external volume reverted by 459e367,
  C14 `e2e-ai` CI job NOT yet applied: it waits for WS5's spec names).
- DECISION M13 (resume, 26/11/2026): phases 5-7 resume on `feat/ai-provider-ollama-verify` from `main` @ 6496758 (the 3.5a branch is
  merged; a new branch keeps the PR history readable). Rejected: committing to `main`; fast-forwarding the merged branch.
- Finding L1 (setup): a `.env` written before 3.5a has no `Secrets__EncryptionKey`; with `ASPNETCORE_ENVIRONMENT` not Development the
  api and worker exit at startup (worker exit 139 observed, `Secrets:EncryptionKey is required outside Development`). Fail-fast is the
  intended O7 behaviour; the lead runs the stack with the `.env.example` dev keys exported in the shell (local `.env` not edited) and
  adds an upgrade note to running-locally.md.
- DECISION M14: WS5 integrated (b87d6fb, no conflicts; 33 new E2E cases, ADR 0102). Its three product findings are fixed by the lead
  and their `test.fixme` removed: F1 `experimental.proxyTimeout: 70_000` in `web/next.config.ts` (above the Api's 60 s test cap, so the
  Api always answers; measured before: 500 after 30 s through :3000); F2 `ProviderForm` is no longer keyed by `updatedAt` (the remount
  dropped the `mutate` onSuccess), the success callback resets the form from the saved provider; F3 the remount AND the `disabled`
  Save button both dropped focus: Save uses `aria-disabled` while saving and `onSubmit` ignores repeats. C14 `e2e-ai` CI job applied
  from WS3's report plus WS5's `E2E_AI: "1"` (without it the job passes by skipping) and `E2E_HANG_BIND: 0.0.0.0`; `api` gets
  `extra_hosts: host.docker.internal:host-gateway` so the F1 test reaches the hanging server on Linux runners (Docker Desktop already
  provides the name). Rejected: keeping F1 as a fixme (the bug is in the shipped tab's main use case: a slow CPU model). Accepted WS5
  DECISIONs: opt-in `E2E_AI=1`, throwaway administrators per limiter window, conditional clean-stack facts (singleton cannot be
  deleted), intercepted 404 for the empty screenshot, 15 s unreachable bound. Checks: web lint/typecheck/build pass; AI specs 18/18
  with F1 (~60 s) and 6/6 UI; full suite `E2E_AI=1` 202 passed, 1 skipped (clean-stack 404), 0 failed, 2.3 min; screenshots retaken
  (the saved screen now shows "AI provider updated."); earlier tasks' screenshots restored.
- DECISION M15 (review 1, one cycle, no second cycle needed): `review1.md` merged; 15 findings, every one fixed, none accepted as is.
  Backend by a fix worker (merged, `review1-fix-report.md`): R1-01 endpoints with user-info / query / fragment refused
  (`Agents.EndpointInvalid`, new text), named client `taskpilot-ollama-<hash>` + Warning filter; R1-02 `AllowAutoRedirect = false`, 3xx
  is unreachable; R1-03 `apiKey` printable ASCII (0x21-0x7E); R1-04 the `.env.example` key refused outside Development (still usable as a
  retired key); R1-08 "invalid model name" is model-not-available, other `OllamaException` is `Llm.InvalidRequest`; R1-09 undeclared
  properties reported on the parent path; R1-10 new `Agents.ModelInvalid` for control characters; R1-14 endpoint stored as typed
  (`OriginalString`). Lead: R1-04 worker gets `ASPNETCORE_ENVIRONMENT`, troubleshooting says to generate a key; R1-05 override snippet
  for prices / retired keys; R1-06 form resets from a newer stored config when clean, "changed elsewhere" + Reload when dirty, fields
  read-only while saving; R1-07 Test button `aria-disabled`; R1-11 focus first invalid field, one failure announcement, `aria-disabled:`
  Button styles; R1-12 `extra_hosts` moved to the opt-in `docker-compose.host-gateway.yml` (CI `e2e-ai` loads it); R1-13 ADRs 0095-0099,
  0101, 0102 and ai-layer.md aligned (Figma `2:618` comparison recorded in 0101); R1-15 "Last saved <time>." without the raw user id.
  UI validators mirror the new server rules on the raw text.
- DECISION M16 (phase 7 finding): with `ASPNETCORE_ENVIRONMENT=Development` (R1-04) the Worker crashed (exit 139): the Development host
  validates the DI graph at build, and `AddDomain` registers the Api's request services (ICurrentUser, IAccessTokenIssuer,
  AttachmentLimits...) that the Worker cannot satisfy and never resolves. The Worker now keeps `ValidateOnBuild = false` (what it always
  had as Production) and `ValidateScopes` in Development. Rejected: stubbing each Api-only dependency in the Worker (whack-a-mole; a stub
  `ICurrentUser` alone was tried and the next missing service appeared); splitting `AddDomain` (a 3.6 refactor, when the Worker gets its
  own stages).

## Final summary (task 3.5a phase 1)

**What works.** Provider-neutral `ILlmClient` (one attempt, strict JSON, schema validation before binding, golden schemas for the six
agent outputs + the probe); Ollama adapter over Microsoft.Extensions.AI / OllamaSharp (timeouts, typed error mapping, no redirects,
endpoint never logged); AES-GCM `ISecretProtector` with key ids, retired keys and fail-fast; admin GetAiProvider / ConfigureAiProvider /
TestAiProvider (admin-only, limiter 5/min, fixed sanitized messages, 60 s cap); R12 model + estimated cost on activity entries and the
timeline chip; Ollama compose profile `ai` (pinned 0.40.18, `qwen2.5:3b` default, `qwen2.5:0.5b` for tests/CI); admin "AI provider"
tab; optional AI seed; E2E (API + UI) with screenshots; CI `e2e-ai` job.

**Agents.** Claude Code for WS0, WS1, WS2, WS4, WS5, review 1 and the review fixes; Codex for WS3 (probe OK: Codex CLI 0.161.0,
approval `never`, sandbox `danger-full-access`, M2/M3).

**Verification on `feat/ai-provider-ollama-verify` (26/11/2026).**

| Check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | clean |
| `dotnet test -c Release` | 1527 Domain + 409 Api passed, 10 live skipped (baseline 1355 + 225 = 1580; now 1936) |
| Live Ollama tests (`TASKPILOT_OLLAMA_URL=http://localhost:11434`) | 10/10 |
| redocly lint / bundle | valid; bundle unchanged; fixture up to date (Api tests) |
| web `lint` / `typecheck` / `build`, raw-colour grep | pass / 0 hits |
| Clean stack WITHOUT profile `ai` (`down -v`, `up --build --wait`) | all services healthy (after M16); Playwright 185 passed, 19 skipped (AI specs), 0 failed, 1.1 min |
| Same stack + profile `ai`, `E2E_AI=1` | Playwright 203 passed, 1 skipped (clean-stack 404 test: the UI spec configured first), 0 failed, 2.2 min (baseline 170) |
| Restart api + worker | healthy; provider config kept (`qwen2.5:0.5b`, `hasApiKey` true); TestAiProvider ok in 1026 ms |
| Log scan (api) | 0 endpoint occurrences, 0 fake-key occurrences |
| CI `e2e-ai` job | NOT RUN (nothing pushed) |

**New ADRs.** 0094-0102 (0102: AI provider E2E strategy, indexed).

**Deviations.** The admin tab is the only AI provider UI (Figma has only a read-only low-fi panel in screen 06, `2:618`; installation-wide
provider, ADR 0101). Commercial provider: phase 2 (Anthropic API). A stored API key cannot be cleared (contract). "Last saved" shows no
author until the contract carries a display name.

**What phase 2 / 3.6 must know.** `ILlmClientFactory.Create(AiProviderConfig)` then `ILlmClient.CompleteAsync<T>(LlmRequest)` returns
`LlmResult<T>` (no exceptions for provider failures; caller cancellation propagates). The client cache key has no API key and the Worker
cache is not invalidated by `AiProviderConfigChanged` (review 1 phase-2 note): the commercial adapter must not capture a key in a cached
client. The Worker registers the Api's request services through `AddDomain` (M16): give the Worker its own registration when 3.6 adds
its stages. Open-ended config keys (prices, retired keys) need a compose override (running-locally.md).

**For Pablo to review afterwards.** PR from `feat/ai-provider-ollama-verify`; the local `.env` predates 3.5a (L1: add a generated
`Secrets__EncryptionKey`); the first real run of the CI `e2e-ai` job (cold model download, Linux host-gateway).
