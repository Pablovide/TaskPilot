# Cross-review B: correctness (agent: Claude Code, read-only)

Read `shared-rules.md`, `contract.md`, ADRs 0164 to 0168 and the reports of the workers. Review the difference between `51fc462` and this branch. You change nothing except `review-correctness.md`. Do not
trust the reports: check the code, and prove a doubt with a throwaway test (deleted before you commit). Do not touch the running compose stack.

- (a) Idempotency at every crash point and with two workers or two messages at once: never a second commit, pull request or comment.
- (b) What is pushed equals what the reviewer approved: line endings, encodings, byte order marks, modes, empty files, delete plus create, edits recorded by an older version.
- (c) Conflict detection: branch moved, deleted, created by someone else, merged and deleted, history rewritten.
- (d) The pre-checks cannot lock a task for ever: failed sync, never synced, removed or replaced link, dead delivery, lost message, broker down, archived and restored project. And they do refuse the case they exist for.
- (e) Every delivery ends in a state that a person sees, with a way forward. Every failure code reaches a text in the web.
- (f) With push off nothing changed: prompts, patch, API answers, screens, hand-over, retry, number of queries. The Minimal golden prompts pass.
- (g) Migration and mappings: constraints match the domain, existing rows, delete behaviour of tasks and projects.
- (h) Tests that prove nothing, CI steps, and documents that say something the code does not do.

`review-correctness.md`: a verdict per letter with evidence, then findings: id (CB-n), severity (blocker, major, minor, note), file and line, concrete scenario, how you verified it, smallest fix. No style remarks.
Say what you did not check. Commit on your own branch, never push, report worker_done with the count per severity.
