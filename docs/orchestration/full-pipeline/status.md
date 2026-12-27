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
| 3 | WS1, WS3, WS4; integrate | done: Domain 2543, Api 934 + 32 opt-in skipped, stubs 33 + 22, web lint / typecheck / build green |
| 4 | Lead: ADR index, docs greps, parity | done: 0123, 0124, 0128, 0129 marked amended; no doc says Full is unavailable; 69 operations |
| 5 | WS5: suite on Minimal, Full specs | done: Minimal 377 passed, 41 skipped, 0 failed; Full specs 10 passed; CI step measured at about 2.2 min |
| 6 | Cross-review (max 2 cycles) | done: cycle 1 answered, cycle 2 has no new finding |
| 7 | Verification + final summary | running |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_027e1ed5f64b | ctx_9825e9152385 | full-pipeline-ws0 (done) |
| 1 | Claude Code | task_02e2c15ac522 | ctx_2262bde7835e | full-pipeline-ws1 (done) |
| 3 | Codex | task_eb8c14668f4f, follow-up task_9605161dc1f8 | ctx_ab197831a379, ctx_c1ba0b60855f | full-pipeline-ws3 (done) |
| 4 | Claude Code | task_41b94e509188 | ctx_e5287a8423fb | full-pipeline-ws4 (done) |
| 5 | Claude Code | task_34ed64430478 | ctx_e98193c1a08f | full-pipeline-ws5 (done) |

## DECISION lines (lead)

- DECISION D1 (A1): not built again. It is in `main` with other names than A1 proposes (migration, sentence case), all tested. Rejected: renaming a
  merged migration, which breaks databases that already applied it; a second migration.
- DECISION D2 (WS2): not dispatched; A1 is verified by the lead and the reviewer. Rejected: a worker with nothing to change.
- DECISION D3 (compose): the lead added the two new token options to `docker-compose.yml` (lead-only file) before WS0, with the defaults of F5.
- DECISION D4 (contract): C3 to C6 fix the section names, the exact life of the feedback, the resume checks and where the static line stands,
  because WS1, WS3 and WS4 work in parallel on them. Reasons in `contract.md`.
- DECISION D5 (WS3 returned once): the first `pipeline-full-design` reviewer waited for a `review-feedback` section that no reviewer receives, so
  a real run would have ended ReviewLoopLimit. It now reads the `diff` section only.
- DECISION D6 (activity): `AgentRunFinished` gains `testCycles` for Full runs (found by WS4, built by WS1). Minimal entries do not change.
- Watch: `ProcessRunnerTests.ProcessRunnerKillsTreeOnCancellation` failed now and then under load in the WS1 and WS4 worktrees; this batch does not
  touch that code. Looked at in phase 6.

## Cross-review 1 (0 blocker, 1 major, 2 minor, 3 notes)

| Finding | Answer |
|---|---|
| R1-01 major: Full cuts task, instruction and plan to the stage share | fixed by WS1, in Full only; before the live runs, because it changes prompts |
| R1-02 minor: caps and budget shares not proved at handler level | fixed: handler test with five caps |
| R1-03 minor: long run summary loses its last lines | fixed: the reason comes before the long texts, in Full only |
| R1-04 note: "completed the tester stage (passed)" has no static hint | accepted: it does not claim a test run, F7 fixes the labels, and the stage detail, proposal and run summary all say it |
| R1-05 note: a review bounce after a tester bounce drops the tester's report | accepted: C4 says so; the next tester judges the whole change |
| R1-06 note: two paths without a committed test | fixed: loop script and StageLimit through the handler |

## Phase 7 checks done early

- A1 upgrade, throwaway PostgreSQL 17 without a volume: schema of `main` before A1 (be59d00) with one stored entry (type 20); type 21 refused. Current
  `db/init/010-schema.sql` applied twice: exit 0 both times, the entry identical (md5 of the row), types 21 and 22 accepted, 23 refused.
  It checks the SQL script. No volume from the old base was started with compose.
