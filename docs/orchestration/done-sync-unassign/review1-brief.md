# Review 1 - read-only cross-review (agent: Claude Code)

Read `shared-rules.md`, `contract.md` (section 2 + C1-C12), `status.md`, `lead-notes.md` and the three `ws*-report.md` of this folder.
You review the integrated product code on your branch against `main` @ be59d00. WS2 is still writing E2E specs (part C); missing specs are not a
finding. You change no file except `docs/orchestration/done-sync-unassign/review1.md`. No question, no push, no `docker` command that changes
anything; the stack on :3000/:8080 is in use by WS2, so read-only requests only. You may run builds, unit tests and throwaway tests
that you do not commit.

## Check (a verdict and evidence for each: file:line, test name or output)

(a) Every path into Backlog or ToDo unassigns, except the escalation. Look for any path that sets the status without `MoveTo`, and for code
    that relied on the old assignee (hand-over, retry, analyst, hand-back, web dialogs, seeder, E2E fixtures).
(b) No message leaves before the commit or after a rollback, a throw or `DiscardChanges`; none is published twice; every consumer of
    `IUnitOfWork` / `IOptimisticUnitOfWork` (Api, Worker, seeder, executor, sweeper) gets the decorator. Service lifetimes are right.
(c) Coalescing under concurrent Done moves, a manual Sync and the Worker writing the link at the same moment. Try to build an interleaving
    that loses a sync, publishes two, or leaves the link Queued with no message and no recovery.
(d) No Done move fails or waits because of the sync, beyond the 2 s bound. A really stale If-Match still answers 412. The retry repeats no
    side effect and returns the right version / ETag.
(e) The shell: nothing inside `(app)` can scroll the document at 1280 and 1440; portalled menus, dialogs, toasts, anchors and dnd still work
    with `main` as the containing block; the loading and login states; no arbitrary values or raw colours.
(f) Docs and ADRs 0158-0160 match the code; no doc contradicts it; every named test exists and would fail if its rule were broken (sample at
    least five by mutation, then restore).
(g) PostgreSQL compatibility: `git diff main --stat` has no change to `EfUnitOfWork.cs`, the DbContext, Conventions, Configurations,
    migrations, snapshot or `db/init`; no raw SQL; ADR numbers >= 0158; the activity types are really absent (C2).

## Output

`review1.md`, committed on your branch (caveman-commit, no attribution): a table `R1-nn | high / low | area | file:line | finding |
suggested fix`, the verdict per item, and what you checked without finding anything. High = contract violation, broken invariant, data loss,
security. Report only what you confirmed; mark anything unconfirmed as such. The table also goes into `worker_done`.
