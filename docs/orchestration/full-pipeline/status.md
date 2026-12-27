# Full agent pipeline (9b): orchestration status

Lead: Claude Code on `feat/full-pipeline`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked, every open point
is a DECISION line below. Contract: `contract.md` (section 2 verbatim + C1-C14). Worker rules: `shared-rules.md`.

## Environment

| Item | State |
|---|---|
| Base | `feat/full-pipeline` from `main` @ c7a7948 (PR #21, `feat/done-sync-unassign`, merged) |
| ADR numbers | last on every branch: 0161; this batch: 0162, 0163 |
| Operations | 69 |
| Migrations | 2 in `main`; this batch adds none (A1 is already there) |
| Baseline backend | Domain 2465 passed; Api 946 passed, 18 skipped (live PostgreSQL tests on); build 0 warnings; format clean |
| Baseline Playwright (Minimal) | 358 passed, 31 skipped, 0 failed |
| Baseline source | run on b052b11 the same day; its tree is identical to `main` @ c7a7948, so it was not repeated |
| Host | Windows 11, Docker Desktop, .NET SDK 10, Orca 1.4.324 |
| Codex | codex-cli 0.161.0; one-turn probe answered |
| Ollama | no local install; image `ollama/ollama` and a compose volume with `qwen2.5:3b` exist (profile `ai`) |

## Agents

| Worker | Agent | Why |
|---|---|---|
| WS0 Foundation | Claude Code | fixed by the prompt |
| WS1 Handler + prompts | Claude Code | fixed by the prompt |
| WS2 Activity types | none | already merged (C1) |
| WS3 Stubs | Codex | probe passed; Claude Code if it hits its quota |
| WS4 Web | Claude Code | fixed by the prompt |
| WS5 E2E | Claude Code | fixed by the prompt |
| review | Claude Code | read-only reviewer |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground | done |
| 2 | WS0; integrate; build + test | done: goldens alone in the first commit (66b2e21), test green there on the base production code; merged; Domain 2492, Api 934 + 32 opt-in skipped |
| 3 | WS1, WS3, WS4; integrate | running |
| 4 | Lead: ADR index, docs greps, parity | - |
| 5 | WS5: suite on Minimal, Full specs | - |
| 6 | Cross-review (max 2 cycles) | - |
| 7 | Verification + final summary | - |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_027e1ed5f64b | ctx_9825e9152385 | full-pipeline-ws0 (done) |

## DECISION lines (lead)

- DECISION D1 (A1): not built again. It is in `main` with other names than A1 proposes (migration, sentence case), all tested. Rejected: renaming a
  merged migration, which breaks databases that already applied it; a second migration.
- DECISION D2 (WS2): not dispatched; A1 is verified by the lead and the reviewer. Rejected: a worker with nothing to change.
- DECISION D3 (compose): the lead added the two new token options to `docker-compose.yml` (lead-only file) before WS0, with the defaults of F5.
- DECISION D4 (contract): C3 to C6 fix the section names, the exact life of the feedback, the resume checks and where the static line stands,
  because WS1, WS3 and WS4 work in parallel on them. Reasons in `contract.md`.
