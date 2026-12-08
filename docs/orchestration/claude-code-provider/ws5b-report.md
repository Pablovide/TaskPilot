# WS5b report - E2E specs for the Claude Code CLI provider

Agent: Claude Code.

## Summary

The API and UI E2E specs for `ClaudeCodeCli` are written and green (17/17) against the running e2e stack with the fake CLI,
including analyst and pipeline runs on the Worker. The whole suite ran in three batches: 325 passed, 27 skipped, 1 failed
that passed on rerun. The first analyst run failed because of the stack's secrets key (fixed by the lead, see below).

## Files

- `web/e2e/api-ai-claude-code.spec.ts`, `web/e2e/admin-ai-claude-code.spec.ts` (new)
- `web/e2e/support.ts` (additive helpers)
- `docs/orchestration/claude-code-provider/screens/`: `form-empty.png`, `form-saved.png`, `test-ok.png`, `test-failed.png`
  (1440x900), this report

## Decisions implemented

C10 (API E2E, UI E2E), C7 and A3/A4/A5 as asserted behaviour.

## Tests added

API: `configure claude code cli returns 200 and get hides the credential`, `get shows credential kind and has api key`,
`test connection is ok with the fake cli and names the cli version`,
`test connection with an auth error returns ok false and the auth message`,
`test connection with a budget error returns the budget message`,
`configure with an endpoint returns 400 endpoint not allowed`, `configure without credential kind returns 400`,
`switch back to ollama works`,
`analyst ask2 then ready runs on the fake cli with model tokens and cost in the activity`,
`pipeline pass runs end to end on the fake cli with model tokens and cost in the activity`,
`member gets 403 on get configure and test`.

UI: `configure claude code through the form`, `credential field shows the stored state and never the secret`,
`test connection shows ok with the cli version`, `test connection shows the auth failure`,
`endpoint is hidden for claude code`, `keyboard walk of the claude code form`.

## ADRs written

None (0153 covers the strategy).

## Verification

| Command | Result |
| --- | --- |
| `playwright test api-ai-claude-code admin-ai-claude-code` | 17 passed |
| suite batch `e2e/admin e2e/agent-handover e2e/analyst` | 39 passed, 8 skipped |
| suite batch `e2e/api-` | 104 passed, 15 skipped |
| suite batch `board logic pipeline-live project-settings screens smoke task-` | 182 passed, 4 skipped, 1 failed |
| rerun `e2e/smoke` | 4 passed |
| provider after the suite | `Ollama`, `http://llm-stub:11434`, `stub-model` |
| `npm run lint`, `typecheck`, `build` | pass |
| `dotnet build -c Release`, `format --verify-no-changes` | 0 warnings, 0 errors; clean |
| `dotnet test` | Api 882 passed, 19 skipped; Domain passed |
| raw-colour / arbitrary-value grep | not applicable, no UI source touched |
| suite with `E2E_AI=1` (real Ollama) | NOT RUN: those specs are among the skips |

- Flake: `smoke.spec.ts` "wrong password shows an error and stays on /login" timed out (150 s) waiting for the login
  response, probably the login rate limit after a long run; it passed on rerun.
- A first full run in the background overlapped later batches, which broke `keyboard walk of the claude code form` (another
  runner changed the shared provider) and timed out some tests. Those results are discarded; the counts above are from
  sequential runs with no other runner.
- Specs that ignore `SCREENSHOT_DIR` rewrote committed screenshots of older tasks; they were restored.

## DECISION items

- The empty form screenshot comes from an intercepted 404 on the page's GET (the singleton cannot be deleted).
- `afterAll` restores the previous Ollama configuration, or the llm-stub one if there was none or it was not Ollama.
- `switch back to ollama works` asserts the stored configuration only: the llm-stub has no script for the connection probe.
- Cost is asserted from the run's tokens with the fake's prices (3 / 15 USD per million), not as "greater than zero".
- The pipeline case skips without outbound network or the member password, as `api-pipeline.spec.ts` does.

## Findings

- Stack configuration (fixed by the lead): with `Secrets__EncryptionKey` empty, Api and Worker each used their own ephemeral
  key. TestAiProvider passed while the analyst run ended `Failed`, "The AI provider cannot run this request.", and the
  Worker logged `Secrets:EncryptionKey is not set; using an ephemeral key`. A developer `.env` without the key will do the
  same with this provider.
- Observation: `StructuredCallHelper` has no branch for `Llm.AuthenticationFailed`, `Llm.ProviderNotInstalled` or
  `Llm.BudgetExceeded`, so an agent run reports the generic reason above for all three.

## Requests for changes outside owned files

- Lead: state in the running-locally docs that this provider needs `Secrets__EncryptionKey` shared by api and worker.
- Lead (optional): specific run reasons for the three new errors.

## Follow-up (review 1: R1-02, R1-07)

### R1-02 - live G6 smoke

`web/e2e/claude-code-live.spec.ts` (new) with `live analyst sample vague`, `live analyst sample medium`,
`live analyst sample clear`, `live pipeline sample on Spoon-Knife`; run command in `docs/dev/running-locally.md`.

| Check | Result |
| --- | --- |
| Live run against the real CLI | NOT RUN: no credential |
| Without `TASKPILOT_CLAUDE_CODE_TOKEN` | 4 skipped, provider untouched |
| Fake token and `E2E_CLAUDE_CODE_LIVE=1` on the e2e stack | 4 skipped, provider untouched |
| `npm run lint`, `typecheck` | pass |

DECISION items:

- Needs `E2E_CLAUDE_CODE_LIVE=1` besides the token, and also skips when the api container's `ExecutablePath` is the fake
  (rejected: reading the TestAiProvider message, which is the same for both).
- Skips when the stored provider is not Ollama: a stored credential cannot be read back, so it could not be restored.
- Afterwards the stored credential is overwritten with a dummy before Ollama is restored, because Ollama keeps it.
- Trace, screenshot and video are off and nothing is attached, so the configure request body is never recorded.
- `maxUsdPerCall` 1 as a money guard.
- `retries` is the run's redelivered attempts; retries of a single model call show only in the Worker log.
- The analyst samples are the three of `analyst-live.spec.ts` (task 3.6).

### R1-07 - cancellation of a running CLI call

Stack rebuilt from 68347df, provider `ClaudeCodeCli` with model `[stub:cc-slow]` and a fake credential, analyst run on a
Backlog task, cancelled through the API about 4 s after it started. `ps -eo pid,ppid,stat,cmd` in the worker, read-only.

| Observation | During the call | After cancellation |
| --- | --- | --- |
| Processes besides `dotnet` (PID 1) and `ps` | fake `claude` (`node`, PID 205, PPID 1, `Sl`) | none |
| Zombies | none | none |
| `/tmp/taskpilot-claude` | one per-call directory | empty |

The run ended `Cancelled` (cancel requested 15:06:42.6, finished 15:06:44.5 UTC, well before the 30 s sleep ends).
The process arguments include `--settings` with the deny-reads rules. The provider was restored to the llm-stub. The 17
Claude Code specs pass again on the rebuilt stack. The signal that ended the process (SIGINT, SIGTERM or kill) was not
observed.

An earlier attempt is not counted: the new fake CLI was mounted while the images still had the old adapter, so every call
was refused (`Llm.ProviderUnavailable`) and there was no process to cancel.
