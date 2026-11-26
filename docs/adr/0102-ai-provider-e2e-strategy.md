# ADR 0102 - AI provider E2E strategy

- Status: Accepted
- Date: 2026-11-26
- Implements: O13 of task 3.5a (`docs/orchestration/ai-provider-ollama/contract.md`)
- Relates to: [0079](0079-e2e-login-fixture-and-login-rate-limit-setting.md) (shared logins), [0085](0085-board-e2e-strategy.md) (data isolation), [0093](0093-attachments-links-activity-e2e-strategy.md) (`test.fixme` for product bugs), [0099](0099-secret-protection-and-ai-provider-admin-operations.md), [0100](0100-ollama-compose-runtime.md), [0101](0101-admin-ai-provider-tab.md)

## Context

The AI provider operations need a live Ollama (compose profile `ai`) that the default stack and the existing CI job do not run.
`AiProviderConfig` is an installation-wide singleton with no delete operation, a stored API key cannot be cleared, and
TestAiProvider is rate limited to 5 calls per minute per administrator. Inference runs on CPU. Only a live stack proves the EF
mapping of the singleton, the Ollama wire format, the connect timeout, the limiter partition behind the web proxy, and the proxy
itself.

## Decision

- **Opt-in with `E2E_AI=1`.** Without it `api-ai-provider.spec.ts` and `admin-ai-provider.spec.ts` skip with a reason, so the rest
  of the suite stays green without Ollama. With it, an unreachable Ollama or a missing model fails the run. Rejected: probing
  with TestAiProvider and skipping on failure; the probe writes the singleton on a stack without Ollama, spends the limiter
  budget, and would turn a broken AI job into a green one.
- **Singleton.** One worker (already the config), `mode: "serial"` in each AI file, every test writes the configuration it
  needs, and `afterAll` restores the working Ollama configuration, also after a failure.
- **Clean-stack facts are asserted when the stack is clean.** The 404 before the first configuration, the 201 and
  `hasApiKey: false` exist only once per database. The specs read the current state first and assert 201 or 200 and the previous
  `hasApiKey` accordingly; the API 404 test skips with a reason on a configured stack. The UI empty state is produced there by
  intercepting the page's GET with the contract's 404 problem, removed before saving. Rejected: deleting the row through SQL
  (the suite only talks to the web origin).
- **Own administrators for the limiter.** Specs that call TestAiProvider create throwaway administrators (deactivated afterwards),
  so no window is shared between files, runs or retries. The 429 test uses a fresh administrator and the Commercial
  configuration, which answers without a network call, so all calls fall in one window. `E2E_AI_TEST_PERMIT_LIMIT` (default 5)
  follows a changed `RateLimiting__AiProviderTest__PermitLimit`. Rejected: waiting for the window to reset.
- **Test model `qwen2.5:0.5b`** (`E2E_OLLAMA_MODEL`, else `OLLAMA_TEST_MODEL`, else that default), endpoint
  `http://ollama:11434` (`E2E_OLLAMA_ENDPOINT`). Only the one-property connection probe runs on it; no test asserts free-form
  model text. The wrong model is a name that does not exist.
- **Bounded time.** A closed port and an unroutable address must answer in under 15 s: the connect timeout is 5 s with one
  attempt, and 15 s is still far from the 60 s cap and the 300 s request timeout. The unroutable address is what exercises the
  connect timeout.
- **Product bugs are `test.fixme`** with a finding in `ws5-report.md` (ADR 0093); F1-F3 were fixed by the lead and their tests
  enabled (status M14). The proxy-timeout test starts a server that never answers on the Docker host (`E2E_HOST_FROM_API`, default
  `host.docker.internal`; `E2E_HANG_BIND`, default `127.0.0.1`, suits Docker Desktop). A Linux runner loads
  `docker-compose.host-gateway.yml` and sets `E2E_HANG_BIND=0.0.0.0` (the CI `e2e-ai` job does both).

## Consequences

- CI needs a job with the `ai` profile that sets `E2E_AI=1`; without the variable the AI specs only report skips.
- After a run the stack holds a working Ollama configuration with a stored (fake) Commercial key.
- Each AI run leaves three deactivated administrators in the database.
