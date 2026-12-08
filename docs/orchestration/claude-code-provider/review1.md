# Review 1 - Claude Code CLI provider (read-only cross-review)

Reviewed `Pablovide/feat-cc-provider-review1` at 8834a54 against `main` @ cbdaeba. No product code changed.

## Findings

| ID | Severity | Area | File:line | Finding | Suggested fix |
|---|---|---|---|---|---|
| R1-01 | high | b | `src/TaskPilot.Infrastructure.Impl/Ai/ClaudeCode/ClaudeCodeEnvironmentBuilder.cs:38`, `ClaudeCodeStdinFormatter.cs:22` | The CLI expands `@<path>` mentions found in stdin by itself, with `--tools ""`. Without `--bare` (OAuth token, the UI default) the file content goes to Anthropic. A task description, comment or repository file holding `@/some/path` can therefore pull any file the `app` user can read (in the worker: clones of other projects) into the model context, and the answer reaches the task. Contradicts the security model (C3, shared rules, ADR 0148). | Set `CLAUDE_CODE_DISABLE_ATTACHMENTS=1` in the environment builder (verified below), optionally also `--settings` with a `Read(//**)` deny rule. Add it to the env tests, ADR 0148, `ai-claude-code-cli.md`, and make the fake CLI refuse without it. Re-check on every CLI upgrade. |
| R1-02 | high | a | `docs/orchestration/claude-code-provider/contract.md:166`, `:241` | The live G6 smoke of C10 (A17: "written but NOT RUN") does not exist: no test, spec or script for it. `status.md` only says NOT RUN. | Write the opt-in smoke and document its command in `running-locally.md`, or record a DECISION that drops it. |
| R1-03 | low | a | `docs/dev/running-locally.md:67` | Says that without `Secrets__EncryptionKey` agent runs fail with "The AI provider cannot run this request.". Since 994dba0 an undecryptable credential gives "The AI provider rejected the credential.". | Update the quoted text. |
| R1-04 | low | a | `src/TaskPilot.Infrastructure.Impl/Ai/ClaudeCode/ClaudeCodeClientFactory.cs:34-38` | A decryption failure is silent. ADR 0099 (Consequences) expects a log line. The admin only sees "rejected the credential", which hides a key mismatch (the W1 case). | Log a warning with the secrets error code only; note in ADR 0149 that this maps to `Llm.AuthenticationFailed`. |
| R1-05 | low | a | `docs/api/modules/admin.yaml:802`, `docs/api/conventions.md:247` | "Omitted on update keeps the stored one" is not true for `ClaudeCodeCli` after a kind or credential type change (ADR 0150: `Agents.ApiKeyRequired`). | State the exception, re-bundle. |
| R1-06 | low | b | `src/TaskPilot.Infrastructure.Impl/Ai/ClaudeCode/ClaudeCodeServiceCollectionExtensions.cs:23` | Development is detected with the key order `DOTNET_ENVIRONMENT`, `ASPNETCORE_ENVIRONMENT`, `environment`, the reverse of `SecretsServiceCollectionExtensions.IsDevelopment`. With conflicting variables the Debug output log can be on in a Production host. | Reuse `IsDevelopment`. |
| R1-07 | low | c | `src/TaskPilot.Infrastructure.Impl/Processes/ProcessRunner.cs:140-176` | The Linux stop path (SIGINT, SIGTERM, `/proc` descendants) has not run anywhere on this branch (WS1: NOT RUN), and no spec uses `[stub:cc-slow]`. | Run `ProcessRunnerTests` on Linux (CI does on push) or cancel one `cc-slow` run on the e2e stack and check the processes. |
| R1-08 | low | a | `docs/api/coverage.md:108`, `:114` | Two rows describe the same contract change. | Merge them. |
| R1-09 | low | b | `web/e2e/fixtures/fake-claude/cli.mjs:31` | The fake checks tools, MCP and credential flags, not `--setting-sources ""`, `--permission-mode dontAsk` or `--no-session-persistence` (unit tests do). ADR 0153 says it refuses wrong isolation flags. | Check them too. |

## R1-01 evidence

Local probe with CLI 2.1.339 on Windows (same version as the images), TaskPilot's flags, an empty environment, per-call HOME and
config, a dummy credential and `ANTHROPIC_BASE_URL` pointing at a listener on 127.0.0.1. A canary file outside the working
directory was named in stdin; the table says whether its content was in a `/v1/messages` request body.

| Variant | Canary content sent |
|---|---|
| API key + `--bare`, `@path` | no |
| OAuth token, `@path` | **yes** |
| OAuth token, same path without `@` | no |
| OAuth token, `@path` in an `<<<ASSISTANT>>>` block | **yes** |
| OAuth token, `--disallowedTools Read` | **yes** |
| OAuth token, `--settings` deny `Read(//**)`, `Read(~/**)` | no |
| OAuth token, `CLAUDE_CODE_DISABLE_ATTACHMENTS=1` | no |

NOT VERIFIED: the same on Linux, and whether `/proc/<pid>/environ` can be mentioned (it would expose the database password, JWT
key and secrets key, since the CLI runs as the same user as the host). Treat it as possible until tested. The exact-string
scrub of stdout would not catch an encoded secret.

## Verdicts

| Item | Verdict |
|---|---|
| (a) contract, ADRs, docs | **FAIL**: R1-02; doc drift R1-03, R1-04, R1-05, R1-08. The other C/A items are implemented or covered by a recorded DECISION. |
| (b) security | **FAIL**: R1-01. Credential path and the rest of the isolation hold. |
| (c) robustness | PASS, with the Linux signal path unverified (R1-07). |
| (d) provider neutrality | PASS. |
| (e) UI and docs | PASS. |

### Stdin passed verbatim (WS1 DECISION)

Acceptable for role-marker look-alikes: the CLI has no tools and the output still goes through the strict parser and schema
validator, so a forged `<<<ASSISTANT>>>` block can only influence the text of an answer, as any prompt injection can. The
DECISION's other premise, that delimiting is enough because the CLI cannot act, is wrong for `@` mentions (R1-01): the CLI
acts on the input before the model sees it.

## Verified without a finding

- Credential path: DTO -> `AiProviderCommands` (protected before the domain) -> `EncryptedSecret` -> factory -> environment only.
  Arguments builder takes no credential; request/result are not records; warnings carry code and model; stdout and stderr are
  scrubbed before parsing or logging; GET and test responses carry no secret. No `sk-ant-...` in the branch history, no
  attribution trailer in its commits; screenshots show empty credential fields. API and worker logs of the stack contain no
  credential variable name or token-like string (count 0).
- Isolation: empty environment plus the allowed variables, one credential variable, `--tools ""`, `mcp__*` disallowed,
  `--strict-mcp-config`, `--setting-sources ""`, `--bare` only for `ApiKey`, per-call 0700 directories deleted in `using`.
- E2E secrets key: only in `docker-compose.e2e.yml`, never loaded by a plain `docker compose up`; the value is the public
  placeholder, which `SecretsServiceCollectionExtensions` refuses outside Development.
- Robustness: timeout and output cap kill the tree; the executor links the Worker's stopping token into the run;
  process-wide semaphore; start failure -> `Llm.ProviderNotInstalled`. Running stack (read-only `docker exec`): api and worker
  have only the `dotnet` process plus the probing shell (no `claude`/`node`), `/tmp/taskpilot-claude` is an empty 0700 tmpfs,
  `claude --version` 2.1.339, startup line logged.
- Ollama: factory branch unchanged apart from cache-key defaults; Ollama tests pass.
- Neutrality: Domain changes are A3, C2/A4/A5, A12 (port), C6 (tester) and the three run reasons; no process or SDK type in
  Domain; no prompt or agent file changed; `ProcessStartInfo` / `new Process` only in `ProcessRunner.cs`.
- UI: labels, `fieldset`/`legend`, `aria-describedby`, native radios, stored-credential hint, `role="status"` live region,
  focus on the first invalid field; raw-colour / arbitrary-value / `style={` grep over changed `web/src` files: zero. The four
  screenshots match the code.
- Commands: `dotnet build -c Release` 0 warnings; `dotnet test` Domain 2402 passed, Api 882 passed, 19 skipped;
  `dotnet format --verify-no-changes` clean; fake CLI node tests 16/16. NOT RUN: Playwright, web lint/typecheck/build, live tests.
