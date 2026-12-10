# ADR 0149 - Claude Code CLI output, usage, cost and error mapping

- Status: Accepted
- Date: 2026-12-08

## Context

The CLI prints one JSON object whose `subtype` is `success` even when it failed (contract A2).

## Decision

- Failure is a non-zero exit, `is_error` true or a non-null `api_error`. `subtype` `success` is never trusted; the only subtype read is `error_max_budget_usd`.
- Success: `structured_output`, else the `result` text, through the strict parser and schema validator used for Ollama.
- Usage: input = `input_tokens` + cache creation + cache read; output = `output_tokens`. Without usage on success the
  tokens are estimated (characters / 4) and flagged.
- Model: the `modelUsage` entry with the most output tokens, else the configured model.
- Cost: `total_cost_usd`, an estimate (ADR 0147). Usage and cost are kept on failures that spent them.
- Errors are classified from `api_error`, then `api_error_status`, then `terminal_reason`, then the error text
  (`result` and `errors`):

| Condition | Error |
|---|---|
| budget cap: subtype `error_max_budget_usd`, or "budget" in the error text with no `api_error` | `Llm.BudgetExceeded` |
| no credential, authentication, organisation not allowed, billing, 401, 403 | `Llm.AuthenticationFailed` |
| rate limit, overloaded, 429, 529 | `Llm.RateLimited` |
| model not found, 404 | `Llm.ModelNotAvailable` |
| prompt too long, output token maximum, 413 | `Llm.ContextTooLarge` |
| not startable, exit 126 or 127, unknown option, unusable work root | `Llm.ProviderNotInstalled` |
| output over the cap; exit 0 without the JSON object; schema violation | `Llm.InvalidOutput` |
| timeout (flagged as timeout), empty output, anything else | `Llm.ProviderUnavailable` |
| caller cancellation | `OperationCanceledException` |

- The credential is replaced in stdout and stderr before they are parsed or logged. They are logged only at Debug in
  Development and never reach a response.

## Options considered

- Classify on `subtype` in general: rejected, it says `success` on errors.
- Treat exhausted turns as `Llm.InvalidOutput`: rejected, the contract maps unknown conditions to unavailable.

## Consequences

The text matches depend on CLI wording. Only the no-credential shape was observed; the other fixtures are synthesized and
should be replaced with scrubbed live output when a credential exists.
