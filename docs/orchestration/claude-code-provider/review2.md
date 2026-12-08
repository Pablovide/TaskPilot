# Review 2 - confirm review 1 fixes (last cycle)

Reviewed `Pablovide/feat-cc-provider-review2` at 723f337. No product code changed. R1-01..R1-09 are all confirmed; no new high
finding, three low ones.

## Review 1 findings

| ID | Verdict | Evidence |
|---|---|---|
| R1-01 | confirmed | `ClaudeCodeEnvironmentBuilder.cs:41` (`CLAUDE_CODE_DISABLE_ATTACHMENTS=1`), `ClaudeCodeArgumentsBuilder.cs:12,38` (`--settings` deny); tests `EnvironmentDisablesFileAttachments`, `ArgumentsDenyEveryFileRead`; canary probe below |
| R1-02 | confirmed (written, live run NOT RUN: no credential) | `web/e2e/claude-code-live.spec.ts` (3 analyst samples + 1 pipeline sample, opt-in), command in `running-locally.md:85-92` |
| R1-03 | confirmed | `running-locally.md:67` quotes `AgentRunReasons.AuthenticationFailed` (`AgentRunReasons.cs:27`) and the log text of `ClaudeCodeClientFactory.cs:55` |
| R1-04 | confirmed | `ClaudeCodeClientFactory.cs:35-39,54-56`: warning with the secrets error code only; noted in `ai-claude-code-cli.md` (see R2-03) |
| R1-05 | confirmed | `conventions.md:247`, `admin.yaml:802`, bundle and fixture; matches `CanKeepStoredKey` in `AiProviderCommands.cs:123-125` |
| R1-06 | confirmed | `ClaudeCodeServiceCollectionExtensions.cs:24` calls `SecretsServiceCollectionExtensions.IsDevelopment` |
| R1-07 | confirmed from the WS5b evidence | `ws5b-report.md` "R1-07": `cc-slow` run cancelled, no process left, work root empty (fake CLI; which signal ended it was not observed). Now, read-only: worker has only `dotnet` plus the probing shell, `/tmp/taskpilot-claude` empty |
| R1-08 | confirmed | one row left, `coverage.md:113` |
| R1-09 | confirmed | `fake-claude/cli.mjs` `checkIsolation`; `node --test cli.test.mjs` 18/18 |

`dotnet test src/TaskPilot.Api.Tests --filter "FullyQualifiedName~ClaudeCode|FullyQualifiedName~Secret"`: 116 passed,
5 skipped (live).

## R1-01 canary probe

One-off `docker run --rm` of `taskpilot-worker:latest` (CLI 2.1.339, image user), fake credential, `ANTHROPIC_BASE_URL` on a
host listener that logged every request body and answered with a reply containing another `@path`. Same flags and environment
as the adapter, per-call HOME / config / empty cwd. Each form named its own canary file; two requests per configuration.

| Configuration | Canaries in request bodies |
|---|---|
| control: OAuth, neither mitigation | absolute, relative `@../`, `@~/`, in a fenced block, in an `<<<ASSISTANT>>>` block, quoted path with a space, directory listing, symlink, `#L1` range |
| OAuth, variable only | none |
| OAuth, `--settings` only | none |
| **adapter, OAuth** (both) | **none** |
| **adapter, API key + `--bare`** (both) | **none** |

Not expanded even in the control: `@file://`, `@/proc/self/environ`, `@/proc/thread-self/environ`, `@/proc/1/environ` (a
variable set on the container did not appear; PID 1 was the probe shell, not `dotnet`), a path without `@`, `@path` in
`--system-prompt`, `@path` in the model's reply. No bypass found. The result holds for this version only (ADR 0148: re-probe on
upgrade). Listener stopped and container removed.

## New findings

| ID | Severity | Area | File:line | Finding | Suggested fix |
|---|---|---|---|---|---|
| R2-01 | low | b | `web/e2e/claude-code-live.spec.ts` `afterAll` | The two restore writes run in sequence: if the dummy-credential PUT fails (e.g. the API is down or the session cannot be renewed), Ollama is not restored and the real credential stays stored; a killed run does the same. The docs promise the restore without this caveat. | Attempt the Ollama restore in a `finally`, and say in `running-locally.md` to check the AI provider tab (and revoke the token if needed) after a failed or interrupted run. |
| R2-02 | low | a | `docs/architecture/ai-claude-code-cli.md:14-16` | The "Flags" list omits `--settings`; only the security section mentions it. | Add it to the list. |
| R2-03 | low | a | `ClaudeCodeClientFactory.cs:35-39` | No test covers the new warning (nothing pins that it carries only the error code). | One factory test with a protector that fails and a capturing logger. |

## Re-check of (b) and (c) where the fixes touched code

- (b) PASS. Live spec: trace, screenshot and video off, no attachment, no retries; the only console output is `observe`, which
  replaces the token; assertion messages carry the response body, and no response holds the credential. It skips without both
  opt-ins, and when the api container reports the fake CLI. That guard answers "not fake" when Docker cannot tell: a mistake
  there would store the real token in an e2e database until `afterAll` replaces it.
- (b) Restore logic: `restore` is set before the first write, a non-Ollama provider is never overwritten, and the credential is
  replaced by a dummy before Ollama is put back. Gap: R2-01.
- (b) The factory warning logs no secret; no `sk-ant-` token other than two test canaries is in the tree.
- (c) PASS. The fixes change no process, timeout or cancellation code.

NOT RUN: Playwright (the live spec was reviewed by reading; WS5b reports 4 skipped without a token), live tests, full
`dotnet test`, web lint / typecheck / build.
