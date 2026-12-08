# Status - AI provider: Claude Code CLI (commercial models)

Lead: Claude Code. Orchestrated with Orca (run run_abd04012c1e4). Resume: `/orchestration <phase>`. Every open point is a
DECISION line below. Contract: `contract.md` (section 2 verbatim + lead amendments A1-A17). Shared worker rules:
`shared-rules.md`.

## Environment

| Item | Value |
|---|---|
| Base branch | `feat/claude-code-provider` from `main` @ cbdaeba (PR #18 merged post-38-fixes; only Codex probe branches unmerged) |
| Precondition | every `docs/orchestration/*/status.md` has its last phase done: PASS |
| Baseline backend | build 0 warnings 0 errors; format clean; Domain 2358 + Api 817 passed, 14 skipped; 69 operations |
| Baseline web | lint, typecheck, build pass; llm-stub 30/30 (post-38 phase 7, same code) |
| Baseline Playwright | not rerun (DECISION B1): `main` = post-38-fixes 7e0aab7 + one spec line; post-38 phase 7: e2e override 305/27/1 (fixed in 7e0aab7), `--profile ai` 324/9/0 |
| Docker | 20.10.22 |
| `TASKPILOT_CLAUDE_CODE_TOKEN` | **no** (live tests and live smoke will be NOT RUN, A17) |
| Codex probe | PASS: SDK 10.0.301, Release 0 warnings, Codex GPT-6, approval `never`, sandbox danger-full-access (ctx_8fe0673ee2a3, branch `Pablovide/cc-provider-codex-probe` kept, worktree removed) |
| CLI probe | Claude Code **2.1.339** (native installer on aspnet:10.0 + curl: 538 MB scratch image); flags A1; output shape A2; no-credential call exit 1 `api_error` "no_credential" |

## Agents

| WS | Agent | Why |
|---|---|---|
| 0 Foundation | Claude Code | prompt |
| 1 CLI adapter | Claude Code | prompt |
| 2 Admin backend + pricing | Codex | probe passed |
| 3 Docker + docs | Codex | probe passed |
| 4 Admin UI | Claude Code | prompt |
| 5a Fake CLI | Codex | probe passed |
| 5b E2E specs | Claude Code | prompt |
| Reviewer | Claude Code | prompt |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (precondition, baseline, branch, contract, probes, briefs) | done |
| 2 | WS0; integrate; migration; db/init | done (M1) |
| 3 | WS1-WS4 + WS5a in parallel; integrate WS1, WS2, WS3, WS5a, WS4 | in progress |
| 4 | Lead changes (ADR index, coverage, parity, greps) | pending |
| 5 | WS5b specs on the e2e stack; live tests + G6 smoke if credential | pending |
| 6 | Cross-review (max 2 cycles) | pending |
| 7 | Verification + final summary | pending |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| codex-probe | Codex | task_ff561e062b60 | ctx_8fe0673ee2a3 | `~/orca/workspaces/TaskPilot/cc-provider-codex-probe` (removed) |
| 0 | Claude Code | task_9deaafed8857 | ctx_696f8ef2912a | `~/orca/workspaces/TaskPilot/feat-cc-provider-ws0` (from b42a84f) |

## DECISION lines (lead)

- DECISION B1 (Playwright baseline): not rerun; `main` is the post-38 phase-7 code (reviewed and fully run yesterday) plus one
  spec line. Rejected: a 35-minute double run that cannot differ.
- DECISION B2 (agents): WS2, WS3 and the WS5 fake CLI to Codex (probe passed); WS0, WS1, WS4, WS5 specs and the reviewer Claude
  Code.
- DECISION B3 (probe without credential): flags and output shape from the pinned binary itself; success fixtures synthesized
  in the probe shape and marked; `--max-turns` default 3 not measured (A1, A2, A17). Rejected: guessing the shape from docs
  alone (the probe showed `subtype` "success" on an error, which the docs do not say).
- DECISION B4 (C5 vs cost): per-call reported cost needs plumbing in AgentRun / StructuredCallHelper / the finished-activity
  handler; allowed as plumbing only (A3, ADR 0147). Rejected: leaving the CLI cost unrecorded, or a per-call activity entry.
- DECISION B5 (fake CLI runtime): the production images stay Node-free; the e2e override brings a node binary (A14).
- DECISION M1 (WS0 integration, 596f46f merged f00fb7e): every named test present (lead-checked by name), ADRs 0145-0147 (index
  rows added). Accepted DECISIONs: endpoint refused even when malformed; `MaxUsdPerCall` rounded to 6 decimals (0 after rounding
  or overflow -> MaxUsdInvalid); negative reported cost dropped, sum capped; cost without tokens kept with zero usage;
  `LlmFailure` usage/model/cost are `init`; process request/result are classes (no record `ToString` leaking a credential);
  `Agents.ApiKeyRequired` text provider neutral, code unchanged. Lead: migration `ClaudeCodeProvider` (CredentialKind int NULL +
  check (0,1), MaxUsdPerCall decimal(18,6), AgentRuns.ReportedCostUsd decimal(18,6), Kind check (0,1,2)); converted to a
  file-scoped namespace (IDE0161 is an error in this repo); db/init regenerated idempotent (BOM/CRLF stripped). Build 0
  warnings, format clean, Domain 2380 + Api 818 (14 skipped).
