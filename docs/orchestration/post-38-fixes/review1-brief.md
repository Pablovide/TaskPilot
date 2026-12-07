# Review 1 - read-only cross-review of the post-3.8 fixes (agent: Claude Code)

Read `shared-rules.md` section 0 (autonomy, safety) and `contract.md` (F1-F10 + C1-C24) in this folder, then `status.md` (DECISION
lines M0-M6 and the worker findings) and the reports `ws0-report.md` ... `ws5b-report.md`, `lead-repro-f6.md`, `lead-repro-f8.md`.
You review the integrated branch in your worktree (branched from `feat/post-38-fixes` after every workstream was merged).

You are READ-ONLY on product code: change no file under `src/`, `web/`, `db/`, `docs/` other than your own review file. Never ask
anything; never push. You may run builds and unit tests. Do NOT start, stop or rebuild Docker (the lead's live smoke may be running
on the stack); you may run read-only `GET` requests or read-only SQL against the running stack if you need runtime evidence.

## Check (each item gets a verdict and evidence: file:line, test name, or command output)

(a) Code vs section 2 and the ADRs: every F item and C amendment implemented as written or covered by a recorded DECISION; no ADR
    (0015, 0016, 0017, 0040, 0069, 0127, 0135-0144) contradicts the code; docs (task-status.md, refinement-round.md, agent-run.md,
    agents/analyst.md, agents/pipeline.md, activity.md, rule-coverage.md, running-locally.md, conventions.md error table, coverage.md)
    match the code.
(b) F6 invariant "refinement rounds are created only by an Analyst run whose task is in Backlog at start AND at commit": read every
    write path to `RefinementRound` (Create, Supersede, AnswerQuestion, Evaluate, ConfirmScore...) and every queue path to Analyst
    runs (queuer, answers, retry, sweeper/resume, seeding); report any path that bypasses the guards.
(c) F8: no run can end non-terminal or terminal without a reason visible in the API (`reason`, `escalationKind`, `failureDetail`)
    and the panel; tolerant matching never accepts an ambiguous match (read `SearchMatcher` / `EditSet` and their tests; try to
    construct a counter-example and say whether a test covers it); the line-number prefix stripping cannot corrupt a real file line
    that starts with digits and `|`.
(d) F3 against blocked tasks (backward moves allowed, forward refused), active runs (C4 refusal on every status change incl.
    PromoteManually via Move, not on reorder), Done reopen (ResolvedAt cleared, Assign/Reassign/FlagBlocked still refused while
    Done), the client mirror `transitions.ts` equal to `TaskTransitions.ForDrag`.
(e) F2 file lifecycle: no delete before the commit; a failed commit leaves the file; orphan cleanup never deletes a key with a row
    or a key younger than 10 minutes, handles a concurrent upload, and cannot escape the storage root (path traversal).
(f) UI: keyboard walk of the collapsible sections (`aria-expanded`, `aria-controls`, Enter/Space), retry buttons and their disabled
    reasons, the reassign and hand-over dialogs (no context note), the picker (humans only); raw-colour / arbitrary-value grep over
    the web files changed since `main` @ cd4b7a1 (zero allowed). Code reading is enough; screenshots are in `screens/`.

## Output

`docs/orchestration/post-38-fixes/review1.md`, committed on your branch (caveman-commit, no attribution, no Co-Authored-By): a
table of findings `R1-nn | severity (high / low) | area (a-f) | file:line | finding | suggested fix`, then a per-item verdict (a-f),
then what you verified without finding anything. High = a contract violation, a broken invariant, data loss or a security issue;
low = everything else. worker_done carries the findings table.
