# Review 2 - confirm review 1 fixes (agent: Claude Code), last cycle

Same rules as `review1-brief.md` (read-only on product code; the e2e stack is running and was rebuilt from 68347df: no
start/stop/rebuild/down; read-only exec and GET allowed; never ask, never push). Read `review1.md` and the "Review 1" triage lines
of `status.md`.

1. Confirm each of R1-01..R1-09 at the branch head (evidence: file:line, test name, command output). For R1-01 also try at least
   two new bypasses against the CLI 2.1.339 in the worker image WITHOUT a real credential (e.g. `@` with relative paths, `~/`,
   URL-like `@file://`, `@` inside a fenced block or after a role marker, `/proc/self/environ`), using a fake
   `ANTHROPIC_BASE_URL` listener you start yourself on the host and a canary file inside a one-off container
   (`docker run --rm ... taskpilot-worker:latest`, never the stack's containers): report whether the canary reaches the listener
   with the adapter's exact flags and environment.
2. Re-check (b) security and (c) robustness only where the fixes touched code, plus the new `web/e2e/claude-code-live.spec.ts`
   (credential never logged, attached or screenshotted; restore logic). New findings in the same table format.

Output: `docs/orchestration/claude-code-provider/review2.md` committed on your branch (caveman-commit style, no attribution, no
Co-Authored-By); worker_done carries the confirmation list and any new findings. Stop your listener and remove your one-off
containers before finishing.
