# Review 1 - read-only cross-review of the Claude Code CLI provider (agent: Claude Code)

Read `shared-rules.md` section 0, `contract.md` (C1-C10, A1-A17), `status.md` (DECISION lines B1-B6, M1-M3, W1 and the worker
notes) and every `ws*-report.md` in this folder. You review the integrated `feat/claude-code-provider` in your worktree.

You are READ-ONLY on product code: change no file outside your own review file. Never ask anything; never push. You may run
builds, unit tests and node tests. The e2e stack is RUNNING (fake CLI): do NOT start, stop, rebuild or `down` it; read-only
`docker compose -f docker-compose.yml -f docker-compose.e2e.yml exec -T worker ...` / `api ...` commands and read-only GET
requests are allowed (e.g. `ps`, `ls /tmp/taskpilot-claude`, `env | cut -d= -f1`).

## Check (each item: verdict + evidence: file:line, test name or command output)

(a) Code vs contract and ADRs 0145-0153 (and 0094-0099, 0009 where they meet): every C/A item implemented or covered by a
    recorded DECISION; no ADR contradicts the code; docs (ai-layer.md, ai-claude-code-cli.md, overview.md, activity.md,
    running-locally.md, admin.yaml, conventions error table, coverage.md) match the code.
(b) Security: the credential path end to end (UI form -> API DTO -> ISecretProtector -> DB -> factory -> client -> process
    environment) never puts the secret in arguments, logs (any level), exceptions, responses, fixtures, screenshots or commits;
    isolation: no tools (`--tools ""`), no MCP, empty cwd, empty base environment, HOME / CLAUDE_CONFIG_DIR per call and removed,
    `--setting-sources ""`, `--bare` only for ApiKey; prompt injection: a task description or repository README that imitates
    the stdin role markers or asks the model to use tools cannot make the CLI act and cannot bypass schema validation (stdin is
    passed verbatim, WS1 DECISION: judge it); the e2e-only fixed secrets key cannot reach a production compose run.
(c) Robustness: timeout, caller cancellation and Worker stop kill the process tree (read ProcessRunner; on the running worker,
    `ps` shows no leftover `claude`/`node` processes after the suite); concurrency limit; CLI missing -> ProviderNotInstalled
    and a clear reason; output cap; Ollama path unaffected (factory, tests).
(d) Provider neutrality: Domain.Contracts / Domain.Impl changes are only those of A3 (cost plumbing), C2 (config) and the three
    run reasons; no SDK or process type in Domain projects; agents and prompts unchanged.
(e) UI and docs vs code: the admin form (labels, help, radios, stored-credential state, a11y: labels, legend, describedby,
    live region, keyboard), raw-colour / arbitrary-value grep over web files changed since `main` @ cbdaeba (zero allowed);
    screenshots in `screens/`.

## Output

`docs/orchestration/claude-code-provider/review1.md`, committed on your branch (caveman-commit style, no attribution, no
Co-Authored-By): findings table `R1-nn | severity (high / low) | area (a-e) | file:line | finding | suggested fix`, per-item
verdicts, then what you verified without a finding. High = contract violation, security issue, data loss, broken invariant;
low = everything else. worker_done carries the findings table.
