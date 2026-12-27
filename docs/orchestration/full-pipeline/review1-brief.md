# Cross-review 1 (agent: Claude Code, read-only)

Read `shared-rules.md` and `contract.md` (F0-F8, C1-C14), then the reports of WS0, WS1, WS3, WS4 and WS5. Review the difference between the base
commit `c7a7948` and this branch. You change nothing except your own report, `review1.md`. Do not trust the reports: check the code. You may
run the unit tests and write throwaway tests or scripts, deleted before you commit. Do not touch the running compose stack.

Check, each with evidence (file and line, or a command and its result):

- (a) **F0.** Check out `c7a7948` in a temporary worktree of your own, put only the golden files and their test on it, and run it: it must pass
  there and here. Look for any other way a Minimal run changed: limits, budgets, options defaults, resume, run summary, activity data,
  API output, UI (one known change: the validation sentence moved to its own block).
- (b) **Feedback and resume.** Walk every point of the Full sequence, first pass and inside each loop, including a reviewer bounce after a tester
  bounce, a retry (new run) after TestLoopLimit, and a cancellation between stages. Same prompts fresh and resumed? Does any stage run twice?
  Does any stage get stale design notes, diff or feedback?
- (c) **Honesty.** Find every place where the tester's text or outcome reaches a person: proposal, API, UI, run summary, task memory and its later
  prompts, timeline, logs, docs. No path may make the product claim that tests ran.
- (d) **Untrusted content.** Design notes and tester summaries enter every prompt escaped and delimited, the UI as text, no log above Detail, no
  run reason. Try an injection that contains a closing section tag.
- (e) **Endings.** Every Full run ends in a terminal state with a visible reason: each escalation kind, unreadable stages, a budget too small for
  `files` plus the never-shrinking sections, provider errors and timeouts in the new stages, the stage cap.
- (f) **A1.** `git diff c7a7948 -- src/TaskPilot.Infrastructure.Impl/Persistence db/init` is empty; the merged migration only replaces the check
  constraint; no `Unassigned` entry on the missing-context escalation.
- (g) **Tests that prove nothing**, CI steps, and documents that say something the code does not do.

`review1.md`: a verdict per letter, then the findings: id, severity (blocker, major, minor, note), file and line, what goes wrong with a concrete
scenario, how you verified it, and the smallest fix. No style remarks. Say what you did not check. Commit it on your own branch, never push, and
report worker_done with the count per severity.
