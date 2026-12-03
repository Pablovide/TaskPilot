# Review 1 - Cross-review of task 3.5b (agent: Claude Code, READ-ONLY on product code)

You review `feat/git-repositories` (= `main` @ 185bcc9 with WS0-WS6 of 3.5b integrated and the lead's fixes, see `status.md`). You
change NO product file: you write `docs/orchestration/git-repositories/review1.md` (and may add throwaway probe scripts OUTSIDE the
repo). The compose stack (project `taskpilot`) is running from the lead's checkout `E:/Projects/UNIVERSITY/TaskPilot` WITHOUT
profile `ai`, on fresh volumes, with the default allow-list (web http://localhost:3000, Api http://localhost:8080, login limit 200,
refresh limit 600). Admin credentials and `Seed__DemoPassword` are in that checkout's `.env`. Outbound HTTPS to github.com works.
Do NOT start, stop, rebuild or `down` the stack and do not apply the e2e override. Work in the worktree Orca gave you.

Read first: `contract.md` (G1-G13 + C1-C14), `status.md` (all DECISION lines and findings, M1-M4), the seven `ws<N>-report.md`,
ADRs 0103-0112, `docs/architecture/git.md`, `messaging.md`, `ai-layer.md` (Repository context), `docs/dev/running-locally.md`,
`docs/api/modules/projects.yaml`.

## What to review (each finding: id R1-NN, severity high/med/low, evidence (file:line, command + output, screenshot), concrete fix)

a. **Code vs contract and ADRs.** Every G-item and C-item implemented as written or with a recorded DECISION; the six operations,
   statuses and errors as in projects.yaml; the context provider's content order, ranking, exclusions, budget and determinism (G7).
b. **Security (the main pass).** SSRF: try through the API and reason through the code: `http://`, user-info URLs, query/fragment,
   hosts resolving to 127.0.0.1 / 10.x / ::1 / 169.254.x, IPv6-mapped IPv4 (`::ffff:127.0.0.1`), decimal / octal / hex IP spellings
   (`2130706433`, `0177.0.0.1`, `0x7f.1`), trailing-dot hosts, uppercase hosts, IDN/punycode, ports, redirects (same host and other
   host) in WS2's `SmartSubtransport`, the address pinning (is the checked address the one connected to? TLS SNI/certificate still
   validated against the host name?). Token: never in a response, a log line (`docker compose logs api worker` after linking with a
   recognisable fake token), the clone's `config` (`docker compose exec worker` read-only `cat`/`ls` under the clones root), an
   exception message or ProblemDetails; sent only to the linked host. Clone store: no path from the request reaches the filesystem;
   no hooks, filters, checkout, submodules, LFS; size and time limits enforced (including during download); deletion and swap safe.
   Context: secret-looking files excluded, delimiters escaped (try a file containing `</file>` in a local fixture), budget never
   exceeded. Rate limit after the lead's F1 fix (partition project + caller).
c. **Messaging.** Publish after commit everywhere (Link, Update, Sync, Unlink); publish-failure recovery; idempotent sync; stale
   messages no-op; DLQ declared and wired (`rabbitmqctl list_queues` through `docker compose exec rabbitmq` is read-only and allowed);
   the consumer's own channel does not delay the agent-run consumer; retry -> dead-letter records a failure first.
d. **Provider neutrality.** No LibGit2Sharp type, clone path or Git concept leaks into Domain.Contracts / Domain.Impl ports beyond
   what C8 allows; Infrastructure.Impl is the only LibGit2Sharp reference (csproj + lock files); no `Process.Start` / git binary.
e. **UI.** Screen 06 (`web/src/app/(app)/projects/[projectId]/settings/**`, `web/src/components/settings/**`) against Figma
   `FdNbFTbitQzgb2yh0j5qzQ` node `2:485` (load the `figma:figma-design-to-code` skill and try the Figma MCP; if it is not signed in,
   record NOT RUN and compare with `docs/design/**`); keyboard walk (Playwright script OUTSIDE the repo against the running stack);
   polling stops on a terminal status and on unmount; live region; Sidebar entry hidden without a project; `/settings` redirect;
   `/admin?tab=projects`; reassign-dialog branch datalist; raw-colour / arbitrary-value grep over `web/src`.
f. **Docs vs code.** git.md, messaging.md, running-locally.md, .env.example and compose vs `GitOptions`, coverage.md (52 of 66),
   conventions error table vs `ProjectErrors`, ADR index rows 0103-0112, overview.md, the worker Dockerfile ownership of the mount.

## Output

`review1.md`: a summary line (counts by severity), the findings table, then the probe log (each request and response status). Commit
it on your branch (caveman-commit skill, no attribution, no Co-Authored-By), then `worker_done`.

## Autonomy

Pablo is NOT available: never ask, never use Orca `ask`, never prompt for permission; decide and record. Never push, never force, never
rewrite history, never touch Docker beyond read-only `docker compose logs` / `ps` / `exec ... cat|ls|rabbitmqctl list_*`, never commit
secrets or real tokens, never add packages. Projects and links you create through the API for probes are fine (test data). If a check
cannot be done, write NOT RUN with the reason and continue.
