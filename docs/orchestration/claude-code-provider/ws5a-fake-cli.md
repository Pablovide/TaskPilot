# WS5a - Fake Claude Code CLI for E2E (agent: Codex)

Read `shared-rules.md` (applies to you exactly as to Claude Code workers), `contract.md` (C10 fake CLI bullet, A2, A14), the
fixtures in `web/e2e/fixtures/fake-claude/fixtures/`, the llm-stub (`web/e2e/fixtures/llm-stub/server.mjs`, its README and
tests: reuse its scenario logic, do not fork it if you can import it), docker-compose.e2e.yml. Branch from the integrated WS0.
Report: `ws5a-report.md` (state Codex version and mode).

## Owns

- `web/e2e/fixtures/fake-claude/**`: `cli.mjs` (Node built-ins only) + `claude` bash wrapper (A14); accepts every C3 flag
  (unknown flag -> exit 1 `error: unknown option`, like the real CLI); refuses to answer (exit 2, clear stderr) if `--tools` is
  not `""`, if `--disallowedTools` is not `mcp__*`, if `--strict-mcp-config` is missing, or if neither or both credential
  variables are set, or if `--bare` is given with `CLAUDE_CODE_OAUTH_TOKEN`; `--version` prints `2.1.339 (Claude Code)`; reads
  stdin; picks the scenario from the `[stub:...]` marker in stdin and the schema of `--json-schema` exactly like the llm-stub
  (ask2, ready, garbage, pipeline-pass, pipeline-bounce1, the post-3.8 ones) and answers with ONE JSON object in the A2 shape
  (`structured_output`, `result`, `usage`, `modelUsage` for `--model`, `total_cost_usd`, `is_error` false, exit 0); extra
  scenarios `[stub:cc-auth]` (exit 1, is_error true, api_error "authentication_failed"), `[stub:cc-budget]` (is_error true,
  budget text, `total_cost_usd` at the cap), `[stub:cc-slow]` (sleeps 30 s, honours SIGINT/SIGTERM). README.md.
- `web/e2e/fixtures/fake-claude/cli.test.mjs` (node --test, file form): `version prints pinned version`,
  `unknown flag exits 1`, `tools enabled is refused`, `missing credential is refused`, `both credentials are refused`,
  `bare with oauth is refused`, `ask2 answers analyst questions in cli shape`, `pipeline-pass answers planner implementer and
  reviewer`, `garbage answers invalid structured output`, `cc-auth exits 1 with authentication error`,
  `cc-budget reports budget error`, `cc-slow stops on sigterm`, `usage and cost are present`.
- `docker-compose.e2e.yml`: the node-binary init service + mounts into api and worker (read-only), and
  `Ai__ClaudeCode__ExecutablePath=/opt/fake-claude/claude` for both. Production compose untouched.
- ADR 0153 (fake CLI strategy: Node binary only in the e2e override, scenarios shared with the llm-stub).

## Checks

`node --test web/e2e/fixtures/fake-claude/cli.test.mjs`; with the e2e stack (`docker compose -f docker-compose.yml -f
docker-compose.e2e.yml up -d --build` is the lead's; you may run `docker compose -f docker-compose.yml -f
docker-compose.e2e.yml run --rm --no-deps --entrypoint /opt/fake-claude/claude worker --version` and one scenario through
stdin) - record the outputs. llm-stub tests stay 30/30.
