# ADR 0099 - Secret protection and the AI provider admin operations

- Status: Accepted
- Date: 2026-11-24
- Implements: O7, O8, O9, C11, C12 of task 3.5a (`docs/orchestration/ai-provider-ollama/contract.md`)
- Relates to: [0008](0008-installation-wide-ai-provider-config.md), [0094](0094-provider-neutral-llm-client-contract.md), [0096](0096-activity-model-cost-and-pricing-port.md)

## Context

`AiProviderConfig` holds an `EncryptedSecret` (the commercial API key) but nothing could produce one, and the three admin operations
(`GetAiProvider`, `ConfigureAiProvider`, `TestAiProvider`) answered 501. The key must never leave the server, never be logged and never be
part of an exception message; the connectivity test targets an address the administrator typed, so it is an SSRF surface.

## Decision

### Secret protection (`ISecretProtector`, Infrastructure)

- **AES-256-GCM**, `System.Security.Cryptography`, no package. A fresh random 96-bit nonce per call (`RandomNumberGenerator`), a 128-bit
  tag. The version and key id are bound to the ciphertext as associated data, so a value cannot be relabelled with another key id.
- **Format** inside `EncryptedSecret.Ciphertext`: `v1:<keyId>:<base64 nonce>:<base64 ciphertext+tag>`. `v1` allows a later algorithm change
  without a migration of the column (the reader dispatches on the version).
- **Keys.** `Secrets:EncryptionKey` is base64 of exactly 32 bytes (env `Secrets__EncryptionKey`); `Secrets:KeyId` (default `k1`, 1-64 of
  letters, digits, `-`, `_`, `.`) is written into every new value. Rotation: put the new key in `Secrets:EncryptionKey` with a new
  `Secrets:KeyId` and keep the old one under `Secrets:RetiredKeys:<oldKeyId>`; old values still decrypt, new values use the new key. Nothing
  re-encrypts old values automatically: saving the configuration again with the key does (the key is write-only, so the administrator
  retypes it). A retired key can be removed once no stored value carries its id.
- **Startup.** `AddInfrastructure` validates the settings eagerly, so API and Worker fail to start (not to answer) outside Development when
  the key is missing or malformed. The message names the setting (`Secrets:EncryptionKey`), never a value. In Development without a key an
  ephemeral key is generated and a Warning is logged on first use; stored secrets then do not survive a restart. Development is read from
  the configuration keys the host itself sets (`environment`, `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`) because Infrastructure has no
  hosting abstraction; an absent value means Production (key required).
- **Failures are values.** `Unprotect` of a malformed string, an unknown key id or a value that fails authentication (tampered ciphertext,
  nonce or tag, or the wrong key) returns a Result failure (`Secrets.Malformed`, `Secrets.UnknownKey`, `Secrets.Tampered`, kept in
  Infrastructure). No exception message, result description, `ToString()` or log line carries the plaintext, a key or the stored value.
  Rejected: throwing, which leaks through exception handlers and logs.

### Admin operations (Domain.Impl `Agents/Providers`)

- **Get.** `Agents.ProviderNotConfigured` (404) when the repository returns null, else a read model with `hasApiKey` and no key. The
  endpoint is shown as typed (the root slash `Uri` adds to a host-only URL is dropped).
- **Configure.** Administrator only (policy, and the domain checks again before the protector is reached). `apiKey` given: trimmed and
  protected **before** the aggregate sees it; omitted: the stored key is kept (a key cannot be cleared). `Configure` the first time (201,
  `Location: /api/v1/admin/ai-provider`), `Update` after (200). The save is checked; a lost race (two first configurations, two edits)
  reloads and retries up to three times, then answers `Concurrency.Conflict`. The `AiProviderConfigChanged` event is dispatched by the
  3.4 dispatcher; the client cache of the factory is dropped by WS1's handler.
- **Test.** Loads the saved configuration (404 when missing), builds the one tiny request (fixed system prompt, user message asking for
  `{ "ok": true }`, the catalogue schema of `ConnectionProbeOutput`, `MaxOutputTokens` 16, temperature 0) and runs it through the
  `ILlmClient` of `ILlmClientFactory` with a 60 s cap linked to the request token. Latency comes from `TimeProvider.GetTimestamp`, so a
  test with a manual clock is exact. A provider failure is a **200 with `ok: false`** and one of the six fixed messages
  (`AiProviderTestMessages`); nothing from the provider, the endpoint or an exception ever reaches the response. `Llm.ProviderUnavailable`
  and the cap firing -> unreachable, `ModelNotAvailable`, `InvalidOutput` (also an answer that parses but says `ok: false`),
  `RateLimited`, `ProviderNotSupportedYet` (Commercial, through the factory's client), anything else -> generic. The model shown is the
  configured one, not what the server echoes. A caller cancellation propagates; an unexpected exception from the client is a bug (failures
  are values) and becomes the sanitized 500, logged with its trace id.
- **Limiter.** `TestAiProvider` spends provider quota, so it has its own policy `admin-ai-provider-test`: fixed window, per administrator
  (JWT subject), default 5 per 60 s, `RateLimiting:AiProviderTest:PermitLimit` / `WindowSeconds`; the 429 is the shared
  `Http.TooManyRequests` problem with `Retry-After`. Authorization runs after the limiter in the pipeline, so a member's call can also
  be counted against their own window before the 403 (they never reach the provider).

### Pricing (`ILlmPricing`, Infrastructure)

Config-backed, ADR 0096 port. **Deviation from O9:** the key shape `Ai__Pricing__<model>__...` cannot address `qwen2.5:3b` because `:` is the
configuration path separator, so pricing is a list: `Ai:Pricing:Models:<n>:Model`, `...:InputPerMTokUsd`, `...:OutputPerMTokUsd` (env
`Ai__Pricing__Models__0__Model=claude-sonnet-5-5`, `Ai__Pricing__Models__0__InputPerMTokUsd=3`, `Ai__Pricing__Models__0__OutputPerMTokUsd=15`).
The model is matched exactly, ignoring case; the first entry wins. Ollama always 0; an unknown or invalid price is null. Cost =
`in / 1e6 * inPrice + out / 1e6 * outPrice`, rounded to six decimals (away from zero); a result outside `decimal(18,6)` is null.

## Consequences

- The key is only ever plaintext in the request body and in memory during `Protect`; `GetAiProvider` and every response carry `hasApiKey`.
- Losing `Secrets:EncryptionKey` makes the stored key unreadable (`Secrets.UnknownKey` / `Secrets.Tampered`); the administrator enters it
  again. Phase 2's commercial adapter will call `Unprotect` and treat a failure as `Llm.ProviderUnavailable` with a log line.
- Compose and `.env.example` must pass `Secrets__EncryptionKey` and `Secrets__KeyId` to `api` and `worker` (WS3); the worker also validates it.
- **Endpoint residual risk (review 1, R1-02), admin-trusted by design.** An administrator can point the api at any http(s) host:
  loopback, compose services, link-local/metadata addresses and (with `host.docker.internal`) the Docker host. Mitigations after
  review 1: redirects are not followed (a 3xx is "unreachable"), endpoints with user-info, query or fragment are refused, the endpoint
  is never logged, and the only feedback is one of the fixed messages. Still open: the distinct messages (model not available vs
  unreachable) are a coarse status oracle, the response size has no cap, and DNS is not pinned. Acceptable because only
  administrators configure it; task 3.5b's repository URLs, which members configure, get an allow-list and an address filter.
- **Key and secret rules after review 1.** `apiKey` is printable ASCII without spaces (0x21-0x7E, max 2000; 400 `errors.apiKey`), so its
  ciphertext always fits the column (R1-03). The committed `.env.example` key is refused outside Development (fail fast, the key is
  never echoed) and accepted only under `Secrets:RetiredKeys` for decryption (R1-04); compose passes `ASPNETCORE_ENVIRONMENT` to the
  worker as well.
- Rejected: a Data Protection key ring (a package, a key store to persist and share between api and worker); a plain `IConfiguration` secret
  per environment (no rotation story, no tamper detection).
