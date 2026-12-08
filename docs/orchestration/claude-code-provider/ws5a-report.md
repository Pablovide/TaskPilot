# WS5a report - Fake Claude Code CLI for E2E

Agent: Claude Code (reassigned from Codex).

## Summary

The fake `claude` is written, tested and runs inside the existing worker image through the e2e override. Scenarios are not
copied: the fake forwards each call to the llm-stub. The full e2e stack was not started.

## Files

- `web/e2e/fixtures/fake-claude/`: `cli.mjs`, `claude` (mode 100755), `cli.test.mjs`, `README.md`
- `docker-compose.e2e.yml`: `fake-claude-node` init service and volume; mounts and `Ai__ClaudeCode__ExecutablePath` for api
  and worker. Production compose and images untouched.
- `docs/adr/0153-fake-claude-code-cli-for-e2e.md`

## Decisions implemented

C10 (fake CLI), A2 (output shape), A9 (ADR 0153), A11 (stdin markers read), A14 (node binary through a volume).

## Tests added

`version prints pinned version`, `unknown flag exits 1`, `tools enabled is refused`, `mcp isolation missing is refused`,
`missing credential is refused`, `both credentials are refused`, `bare with oauth is refused`,
`ask2 answers analyst questions in cli shape`, `in process stub answers without a stub service`,
`pipeline-pass answers planner implementer and reviewer`, `pipeline-bounce1 bounces once across processes`,
`garbage answers invalid structured output`, `cc-auth exits 1 with authentication error`, `cc-budget reports budget error`,
`cc-slow stops on sigterm`, `usage and cost are present`.

## ADRs written

0153.

## Verification

| Command | Result |
| --- | --- |
| `node --test web/e2e/fixtures/fake-claude/cli.test.mjs` | 16/16 (Node 26, Windows) |
| `node --test web/e2e/fixtures/llm-stub/server.test.mjs` | 30/30 |
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain 2380 passed; Api 818 passed, 14 skipped |
| `npm run lint`, `typecheck`, `build` (after `npm ci`) | passed |
| raw-colour / arbitrary-value grep | not applicable, no UI file touched |
| `docker compose -p taskpilot ... run --rm --no-deps -T --entrypoint /opt/fake-claude/claude worker --version` | `2.1.339 (Claude Code)` |
| same, `[stub:ready]` on stdin, `FAKE_CLAUDE_STUB_URL=inprocess` | exit 0, `is_error` false, `isReady` true, tokens 100/50, `total_cost_usd` 0.00105 |
| e2e stack: default `http://llm-stub:11434` path from api/worker | NOT RUN (the stack is the lead's) |

The compose runs used the existing `taskpilot-worker` image (not rebuilt), after
`run --rm --no-deps fake-claude-node` filled the volume; the volume was removed afterwards. On Windows the SIGTERM test
only proves the process ends; the 130/143 handlers were not exercised on Linux.

## DECISION items

- Scenarios come from the running llm-stub over HTTP, because every CLI call is a new process and `pipeline-bounce1` /
  `pipeline-retry-pass` need state. Rejected: stub inside each process (kept only as `FAKE_CLAUDE_STUB_URL=inprocess`).
- The connection probe (`ok` schema) is answered by the fake: the llm-stub returns analyst output for it.
- `cc-*` markers are also read from `--model`, because the TestAiProvider prompt is fixed. Rejected: a marker in the
  credential.
- `cc-budget` shape (`subtype` `error_max_budget_usd`, `api_error` null, exit 1, result `Reached maximum budget ($x)`) is an
  assumption, not recorded from the real CLI.
- A positional argument is rejected like an unknown option.

## Requests for changes outside owned files

- WS1 / lead: `ClaudeCodeResultParser` must map the `cc-budget` shape above to `Llm.BudgetExceeded` (`is_error` true,
  `api_error` null, "budget" in `result`), and `api_error` `authentication_failed` to `Llm.AuthenticationFailed`.
- WS1: keep the A11 markers `<<<USER>>>` / `<<<ASSISTANT>>>`; the stub's `ask2` follow-up reads only user messages.
- WS2: `AiProviderTester.MessageFor` has no case for the three new codes in this branch; the auth E2E needs it.
- WS5b: for "test failed", save the provider with model `[stub:cc-auth]`.
