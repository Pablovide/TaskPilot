# Review 2 - Second (last) review cycle of task 3.5b (agent: Claude Code, READ-ONLY on product code)

Cycle 2 of at most 2. Scope: the review 1 fixes only, i.e. the diff `d1fd8dd..76453fb` of `feat/git-repositories` (fix commit
d86a225 and the lead's docs commits ad20f1c, 76453fb), read against `review1.md`, `review1-fix-brief.md` and
`review1-fix-report.md`. You change NO product file: you write `docs/orchestration/git-repositories/review2.md` (probe scripts stay
OUTSIDE the repo).

The compose stack (project `taskpilot`) runs from the lead's checkout `E:/Projects/UNIVERSITY/TaskPilot` at 76453fb, WITHOUT profile
`ai`, on fresh volumes, default allow-list (web http://localhost:3000, Api http://localhost:8080; admin credentials and
`Seed__DemoPassword` in that checkout's `.env`; outbound HTTPS works). Do NOT start, stop, rebuild or `down` it; read-only
`docker compose logs` / `ps` / `exec ... cat|ls|rabbitmqctl list_*` only. Work in the worktree Orca gave you.

## Check

1. Each of R1-01..R1-13: is it fixed as the brief decided (or with a recorded DECISION), with a test, and does the fix hold live
   where it can be probed (R1-01 with https://gitlab.com/gitlab-org/gitlab-test.git; R1-03 host change drops `hasCredentials`;
   R1-04 non-string credentials 400; R1-05 parallel Syncs publish at most one message (count `Published` / consumer log lines or
   queue stats); R1-06 upper-case id after the limit is 429; R1-09 a non-default port 400; R1-13 button variant).
2. Regressions the fixes could introduce: `syncStale` semantics (can a healthy long sync be re-queued while running and cause two
   concurrent clones of one link? is the Worker's per-link gate still effective?), the rowversion on every write path (Worker,
   Api, unlink cascade to RepositoryBranches), publish with `CancellationToken.None` (bounded? no hung requests), the consumer
   resubscribe loop (no tight loop on a broker that refuses), `host:443` equivalence, IDN authority comparison.
3. Docs vs code for the changed behaviour (projects.yaml, git.md, ADR 0103/0106/0108/0110/0111 amendments, flows/repository-link.md,
   running-locally.md, schema.md, domain-model.md).

## Output

`review2.md`: summary line (counts by severity high/med/low), findings R2-NN with evidence and a concrete fix, the per-finding
verdict table for R1-01..R1-13, the probe log. Commit it (caveman-commit skill, no attribution, no Co-Authored-By), then
`worker_done`.

## Autonomy

Pablo is NOT available: never ask, never use Orca `ask`, never prompt; decide and record. Never push, never force, never rewrite
history, never commit secrets or real tokens, never add packages. Projects and links you create for probes are fine. If a check
cannot be done, write NOT RUN with the reason and continue.
