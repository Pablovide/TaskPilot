# Post-3.8 fixes orchestration status (task detail, transitions, hand-over, agent retries)

Lead: Claude Code on `feat/post-38-fixes`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below. Contract: `contract.md` (F1-F10 verbatim + lead amendments C1-C24). Shared worker
rules: `shared-rules.md` (section 0 + shared rules, part of every brief).

## Environment

| Item | State |
|---|---|
| Base | `feat/post-38-fixes` from `main` @ cd4b7a1 (`feat/agent-pipeline` merged as PR #17) (C1) |
| Baseline backend | `dotnet build TaskPilot.slnx -c Release` 0 warnings 0 errors; `dotnet format --verify-no-changes` clean; `dotnet test` 2216 Domain + 794 Api passed, 14 skipped |
| Baseline web | `lint`, `typecheck`, `build` pass; stub `node --test e2e/fixtures/llm-stub/server.test.mjs` 24/24 (the directory form fails on Windows) |
| Baseline Playwright | not rerun in phase 1 (DECISION B1): 3.8 phase 7 on the same code: e2e override 263/23/1 flaky; `--profile ai` 264/24/0 |
| Operations | 64 of 67 implemented; this batch adds RemoveAttachment and RetryAgentRun (69) (C20) |
| Orca CLI | 1.4.261 |
| Docker | 20.10.22 (daemon running) |
| Ollama | image `ollama/ollama:0.40.18`; volume `taskpilot_taskpilot-ollama-data` holds `qwen2.5:0.5b` and `qwen2.5:3b` |
| Toolchain | .NET SDK 10.0.301, codex-cli 0.161.0 |
| Codex | probe OK: codex-cli 0.161.0, approval `never`, sandbox `danger-full-access`, .NET 10.0.301, Release build 0/0, commit ddd447c on its scratch branch with the configured identity, no attribution |
| F8 fixture | `octocat/Spoon-Knife` reachable (HEAD d0dd1f6), github.com in the e2e allow-list (C17) |
| Figma MCP | checked by WS4 |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Foundation | Claude Code | Claude-only in the prompt; critical path |
| WS1 F6 + analyst retry | Claude Code | Claude-only |
| WS2 F8 + pipeline retry | Claude Code | Claude-only |
| WS3 Task API | Codex | "Claude Code or Codex", probe passed; tests and ADR listed by name |
| WS4 Web | Claude Code | Claude-only (Figma MCP) |
| WS5a LLM stub | Codex | "Claude Code or Codex" for the stub; tests listed by name |
| WS5b E2E specs | Claude Code | Claude-only |
| review | Claude Code | read-only reviewer |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, Codex probe, Ollama models, fixture repo, contract, status, briefs) | done |
| 2 | Dispatch WS0; lead reproduces F6/F8 live meanwhile; integrate; migrations; db/init; checks | in progress |
| 3 | Dispatch WS1-WS4 + WS5a; integrate WS1, WS2, WS3, WS5a, WS4 | pending |
| 4 | Lead changes (ADR index, coverage, parity, docs greps) | pending |
| 5 | WS5b specs against the e2e stack; live smoke | pending |
| 6 | Cross-review (max 2 cycles) | pending |
| 7 | Verification + final summary | pending |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| codex-probe | Codex | task_f6f516921bb4 | ctx_743a638c878c | `~/orca/workspaces/TaskPilot/post38-codex-probe` (removed after the probe; run_abd04012c1e4) |

## DECISION lines (lead)

- DECISION B1 (Playwright baseline): not rerun in phase 1. `main` @ cd4b7a1 is the 3.8 phase-7 code merged; the full suite runs
  in phases 5 and 7. Rejected: a full double run now (time box 13/12, host memory).
- DECISION B2 (probe): passed; its worktree removed with `orca worktree rm`; its branch (one probe commit, not merged) kept
  (deleting it needs `-D`; section 0 forbids forcing).
- DECISION B3 (agents): WS3 and WS5a to Codex; the rest Claude Code as the prompt fixes.
- DECISION B4 (reproduction ownership): one Docker stack cannot serve parallel workers that need different AI providers on the
  same ports. The lead reproduces F6 (stub) and F8 (`--profile ai`, Ollama) live during phase 2 while WS0 works (those paths are
  unchanged by WS0) and writes `lead-repro-f6.md` / `lead-repro-f8.md`; WS1 and WS2 prove their fixes with regression unit tests
  and may use the running stack (WS2 owns the provider config during phase 3). Rejected: per-worker stacks (fixed host ports,
  memory).
- Contract amendments C1-C24: see contract.md (base, transition table, PromoteManually score, move refusal order, attachment
  lifecycle and cleanup age, optional note, block author, run trigger, analyst retry caps and supersede, pipeline retry order,
  F6 guards, ReplaceFile, tolerant matching, retry feedback, failureDetail, timeouts, Spoon-Knife fixture, errors, activity
  types, operation count, ownership split, web key, stub scenarios, docs sweep).
