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
| 7 | Verification + final summary | done |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 0 | Claude Code | task_027e1ed5f64b | ctx_9825e9152385 | full-pipeline-ws0 (done) |
| 1 | Claude Code | task_02e2c15ac522 | ctx_2262bde7835e | full-pipeline-ws1 (done) |
| 3 | Codex | task_eb8c14668f4f, follow-up task_9605161dc1f8 | ctx_ab197831a379, ctx_c1ba0b60855f | full-pipeline-ws3 (done) |
| 4 | Claude Code | task_41b94e509188 | ctx_e5287a8423fb | full-pipeline-ws4 (done) |
| 5 | Claude Code | task_34ed64430478 | ctx_e98193c1a08f | full-pipeline-ws5 (done) |
| review | Claude Code | task_198cfb9c3e3b, cycle 2 task_ab7205654552 | ctx_f13ab99066eb, ctx_1c6308c0a4a8 | full-pipeline-review1 (done) |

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
- Known, not fixed: `ProcessRunnerTests.ProcessRunnerKillsTreeOnCancellation` failed now and then under load in the WS1 and WS4 worktrees; this batch does not
  touch that code, and every lead run passed. On Windows the stop is only a kill of the process tree; Git Bash children can probably escape it. Linux
  (containers, CI) uses another stop sequence. The cause is not proven.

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

# Final summary

Requirement 9b works: a run queued with the Full profile goes through planner, architect, implementer, reviewer and tester, with separate review and
test loops and findings routed by type. Minimal is the default and did not change. The branch `feat/full-pipeline` is not pushed and not merged.

## What changed, and how it was verified

| Id | Result | Verified by |
|---|---|---|
| F0 | Minimal prompts, limits, budgets, proposal and run summary unchanged. In the UI the validation sentence moved from a caption to its own block; its text is the same | goldens committed first (66b2e21) and green on the base code; reviewer: 492 Minimal runs byte-identical to c7a7948 |
| F1 | Five-stage sequence, both loops, TestLoopLimit with retry | domain, handler and E2E tests |
| F2-F4 | `architect.v1`, `implementer.v3`, `reviewer.v2`, `tester.v1`; the static line is written by code | prompt and injection tests; two live proposals read |
| F5 | Feedback and resume from the recorded stages; budgets by profile; required inputs never cut in Full | resume theory (24 cut points); reviewer: 2354 resumes of random runs; Worker restart E2E |
| F6 | `designNotes`, `architect`, `tester` in the API, 69 operations; `testCycles` in the timeline data; run summary | parity tests, redocly 0/0 |
| F7 | Five chips, Test n/3, details, Design notes, Validation, TestLoopLimit text | logic specs, UI E2E, screenshots |
| F8 | Stubs, Full specs, CI steps, live spec with profile | below |
| A1 | Already in `main` (PR #21, ADR 0161). No migration in this batch | upgrade check above; E2E of both entries |

| Check on the final code | Before | After |
|---|---|---|
| Domain tests | 2465 | 2560 |
| Api tests, live PostgreSQL on | 946 passed, 18 skipped | 948 passed, 18 skipped |
| Playwright on Minimal, empty volumes | 358 passed, 31 skipped | 377 passed, 41 skipped, 0 failed |
| Playwright Full specs | - | 10 passed, 0 failed |
| Stub node tests | not counted in the baseline | 33 + 22 |

Build 0 warnings, format, web lint, typecheck and build clean. **Not run:** the CI workflow (nothing was pushed), paid providers, and the A1
upgrade on a compose volume (the SQL script was checked on a throwaway database instead).

## Live observations (one run per profile, not a benchmark)

Same README task on octocat/Hello-World, `qwen2.5:3b` on CPU, budget 50 000, `Agents__RunTimeoutSeconds=1500`, Full first, then Minimal.

| | Minimal | Full |
|---|---|---|
| Outcome | Succeeded, attempt 1 | Succeeded, attempt 1 |
| Stages | P, I, R: all Pass | P, A, I, R, T: all Pass |
| Review / test loops | 0 / - | 0 / 0 |
| Model calls | 3 | 6 (one invalid implementer answer, retried) |
| Tokens | 4 002 | 9 242 |
| Time | 43 s | 97 s |
| Patch | README, one line, correct | the same patch |

- The task is too small to show a benefit of Full: same patch, 2.3 times the tokens and the time. About 1 800 tokens of the difference are the retry.
- The design notes repeat the task, call the file `README.md` (it is `README`) and quote a status text of the prompt. The tester's text claims no test
  run. The small model follows the templates but adds little.
- One run each says nothing about success rates.

**Context window (important for the evaluation, both profiles).** Ollama served the model with a context of 4096 tokens, and TaskPilot does not set
one. The longest prompt here had 1 809 tokens, so nothing was cut. With a real repository, or a Full prompt that also has a design, a rejected diff and
feedback, prompt plus answer can pass 4096. TaskPilot's budgets do not know this limit, so such a run could work on incomplete input without a
sign. Not tested here. Not changed, because it would change the Minimal runs under evaluation. If it is changed, use the same value for both
profiles and repeat the earlier Minimal runs: `OLLAMA_CONTEXT_LENGTH` in the environment of the `ollama` service.

## How to run the evaluation on Full

1. In `.env`: `POSTGRES_PASSWORD=<yours>` (your present file has none), `Agents__Pipeline__Profile=Full`, `Agents__RunTimeoutSeconds=1500` (never above 1700).
2. `docker compose --profile ai up --build -d --wait`; when the stack already runs: `docker compose up -d api worker`.
3. Admin, AI provider: maximum tokens per run at 1.5 times the Minimal value (75 000 for 50 000).
4. From `web/`: `E2E_PIPELINE_LIVE=1 OLLAMA_MODEL=qwen2.5:3b E2E_MEMBER_PASSWORD=<Seed__DemoPassword> npx playwright test e2e/pipeline-live.spec.ts`. This spec sets
   50 000 tokens itself. `web/test-results/pipeline-live.json` has the profile and the stages of the README task; copy it before the next run.
5. Back to Minimal: remove the first setting and recreate `api` and `worker`. Queued runs keep their own profile.

## ADRs

Written: 0162 (Full profile by configuration), 0163 (architect, tester, routing, static line). Amended: 0123, 0124, 0128, 0129.

## Known limits

- The tester only reads: it can miss what running the code would show.
- The architect cannot add a file to the plan's list; it can only say that one is missing.
- The profile is one setting for the installation, not a choice per run or project.
- 20 stages per run can end it before both loops are used up.
- A review bounce after a tester bounce replaces the tester's report (C4, R1-05).
- The board chip is as fresh as the last board load, as in Minimal.
- Seen once, cause unknown: in one early Full run of WS5 a page stayed on "Loading..." after sign-in. Not seen again in four UI runs and 292 sign-ins.

## Impact on the TFG report

- Table 2, row 9b: implemented, with a static tester (requirement 13 stays open).
- Tables 12 and 14: test counts, the live observations above, the two profiles.
- Section 2.3.3: five stages, routing of findings, two loops. Section 2.4.3: prompts, budgets by profile, static line, context window.
  Section 2.10.5: how Minimal was kept identical, resume checks, live comparison and its limits.
- AgentRun state machine figure: Architect and Tester, TestLoopLimit (`docs/architecture/state-machines/agent-run.md` has the diagram).
- Counts: last ADR 0163 (160 files), 2 migrations, 69 operations, tests as above.

## Merge order

Only `feat/full-pipeline` into `main`; it already holds every worker branch and has no other branch below it. Worker worktrees and branches
(`full-pipeline-ws0`, `ws1`, `ws3`, `ws4`, `ws5`, `review1`) were left in place.
The stack is down, its test volumes are removed, the Ollama models are kept, and the default profile is Minimal.
