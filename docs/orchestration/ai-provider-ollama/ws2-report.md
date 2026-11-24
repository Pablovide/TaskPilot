# WS2 report - Secrets and admin backend

Agent: Claude Code. Branch `Pablovide/feat-ai-provider-ollama-ws2` (worktree `feat-ai-provider-ollama-ws2`). Never pushed.

## Summary

AES-GCM `ISecretProtector` with startup validation and key-id rotation, the config-backed `ILlmPricing`, the Domain.Impl services for
GetAiProvider / ConfigureAiProvider / TestAiProvider (only Domain ports used, tested with fakes), the three real controller actions with a
per-admin limiter for TestAiProvider, ADR 0099. The three operations are exercised through the real MVC pipeline (loopback Kestrel with the
production auth, policy and limiter setup); only SQL Server persistence and the LLM are fakes.

## Files

- Infrastructure.Impl: `Secrets/{AesGcmSecretProtector,SecretsOptions,SecretProtectionErrors,SecretsServiceCollectionExtensions,AiAdminServiceCollectionExtensions}.cs`,
  `Ai/Pricing/{ConfigLlmPricing,PricingServiceCollectionExtensions}.cs`; `InfrastructureServiceCollectionExtensions.cs` (+ one call
  `.AddAiSecretsAndPricing(configuration)` and its `using`).
- Domain.Impl: `Agents/Providers/{AiProviderCommands,AiProviderQueries,AiProviderTester,AiProviderReadModel,ConfigureAiProviderOutcome,AiProviderTestOutcome}.cs`;
  `DomainServiceCollectionExtensions.cs` (3 lines).
- Api: `Controllers/Admin/AiProviderController.cs`, `Contracts/Admin/{AiProviderMappings,AiProviderErrorFields}.cs`, `AiProviderTestResult.cs`
  (`message` omitted when null), `ConfigureAiProviderRequest.cs` (`[EnumDataType]` on `kind`), `Auth/AuthPolicies.cs` (+`AiProviderTestRateLimit`),
  `Auth/AuthServiceCollectionExtensions.cs` (+ the one policy and `DefaultAiProviderTestPermitLimit`).
- Tests: Domain.Tests `Agents/Providers/{AiProviderFakes,AiProviderCommandsTests,AiProviderTesterTests}.cs`; Api.Tests
  `Infrastructure/{AesGcmSecretProtectorTests,SecretsStartupTests,ConfigLlmPricingTests}.cs`, `Http/{AiProviderHarness,AiProviderHttpTests,AiProviderLimiterConfigTests}.cs`.
- Docs: `docs/adr/0099-secret-protection-and-ai-provider-admin-operations.md`, this report.

## Decisions implemented

O7 and C12 (protector, `Secrets__EncryptionKey` / `Secrets__KeyId`, fail fast, ephemeral key in Development), O8 (the three services),
O9 (pricing; key shape changed by the lead, see DECISION), O11 (`ProducesResponseType` exactly as admin.yaml, no 501), C8 (messages), C11
(one registration call in Infrastructure, three lines in Domain, one limiter), C18 (ADR 0099).

## Runtime status codes

| Operation | Codes |
|---|---|
| `GetAiProvider` GET `/api/v1/admin/ai-provider` | 200; 401 `Auth.Unauthenticated`; 403 `Auth.AdminRequired`; 404 `Agents.ProviderNotConfigured`; 429 |
| `ConfigureAiProvider` PUT `/api/v1/admin/ai-provider` | 201 (+ `Location: /api/v1/admin/ai-provider`) first time, 200 after; 400 (`Agents.ModelRequired`, `MaxTokensInvalid`, `EndpointRequired`, `EndpointInvalid`, `ApiKeyRequired`, and binder errors for a bad `kind`, empty model/apiKey, `maxTokensPerRun` < 1) with `errors[field]`; 401; 403; 429. Edge only: 409 `Concurrency.Conflict` after three lost races (see requests) |
| `TestAiProvider` POST `/api/v1/admin/ai-provider/test` | 200 (`ok` true, or `ok` false + one of the six fixed messages; `message` absent when ok); 401; 403; 404 `Agents.ProviderNotConfigured`; 429 `Http.TooManyRequests` + `Retry-After` |

An unexpected exception from the LLM client is a 500 `Common.Unexpected` (nothing leaked, logged with the trace id).

## Config keys

| Key (env) | Meaning |
|---|---|
| `Secrets:EncryptionKey` (`Secrets__EncryptionKey`) | base64 of 32 bytes; required outside Development (api AND worker fail to start without it) |
| `Secrets:KeyId` (`Secrets__KeyId`) | id written into new values, default `k1`; 1-64 of `[A-Za-z0-9._-]` |
| `Secrets:RetiredKeys:<keyId>` (`Secrets__RetiredKeys__<keyId>`) | optional old keys that still decrypt after a rotation |
| `RateLimiting:AiProviderTest:PermitLimit` / `WindowSeconds` (`RateLimiting__AiProviderTest__PermitLimit`) | default 5 / 60, per admin |
| `Ai:Pricing:Models:<n>:Model` / `InputPerMTokUsd` / `OutputPerMTokUsd` | per-million-token USD prices. Env example for the lead (`.env.example`, running-locally.md): `Ai__Pricing__Models__0__Model=claude-sonnet-5-5`, `Ai__Pricing__Models__0__InputPerMTokUsd=3`, `Ai__Pricing__Models__0__OutputPerMTokUsd=15` |

Generate a key: `openssl rand -base64 32` (PowerShell: `[Convert]::ToBase64String((1..32 | % { [byte](Get-Random -Max 256) }))` is NOT cryptographic; use
`[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))`).

## Tests added

Domain.Tests (+53 over WS0's 1448, 1501 total): Configure (first 201 vs update, key protected before the domain, omitted key kept, replaced
key, whitespace key, switch to Ollama keeps key, every domain error branch, non-admin never reaches the protector, undefined kind, protector
failure, lost race retried, endless race, other save failure, endpoint shown as typed), Get (404, no key), Test (404, success with exact
latency from a manual clock, the probe request exactly, factory gets the saved config, all 8 failure classes -> fixed message, no leak of
raw text/endpoint, `ok:false` answer, own timeout -> unreachable, caller cancellation propagates, unexpected exception propagates,
Commercial -> not supported yet).
Api.Tests (+89, 314 total): protector (round trip, unicode, format, distinct nonces x50, tamper nonce/ciphertext/tag, relabelled key id, unknown
id, wrong key, retired key, 10 malformed formats, no plaintext/key/ciphertext in ToString/errors, key copy), startup (fail fast x3 environments,
Development ephemeral key + Warning for the 3 environment keys, persistence across restarts, bad key/key id without echo, retired keys,
reused id), pricing (Ollama 0, formula, rounding, zero, unknown, blank, one price missing, invalid prices, case, colon-bearing model
`vendor.model:3b-instruct` from a list entry, exact not prefix, first wins, range, reload, environment variables), HTTP through Kestrel
(401 x3, 403 x3 with nothing run, 404 x2, 201 + Location then 200, contract shape and exact property set, key encrypted in storage and never
returned, omitted key kept, 400 domain rules with field, 400 binder rules, 429 after 5 with `Retry-After`, per-admin budget, configurable
limit, provider failure and Commercial messages, 500 without leak). Authorization parity and runtime-vs-contract parity stay green.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1501/1501, Api.Tests 314/314, 0 skipped |
| `web/` lint, typecheck, build, raw colour grep; Playwright suite | NOT RUN: WS2 touches no web file and no stack was started |

Only a live stack proves (WS5): the EF mapping and save of `AiProviderConfig` through `EfUnitOfWork.SaveCheckedAsync` (the real unit of work
was not used; the retry on a lost race needs SQL Server), the 3.4 dispatcher actually delivering `AiProviderConfigChanged` after the save,
the real `ILlmClient` (WS1) behind TestAiProvider (model-not-available, unreachable bounded time, rate limited by the provider), the
Next rewrite (limiter partition by admin id, not by IP), and that api and worker start in compose with the keys WS3 passes.

## DECISION items

- **Pricing keys are a list** (`Ai:Pricing:Models:<n>:...`), per the lead: `:` in model names cannot be a key segment. Rejected: O9's `Ai__Pricing__<model>__...`.
- **Environment detection from configuration** (`environment`, `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`): Infrastructure has no Hosting.Abstractions and a package may not be added. Absent = Production (key required). Rejected: a new parameter on `AddInfrastructure` (DI/Program files are lead-only).
- **Eager validation at registration** (not `ValidateOnStart`): same effect (the host does not start) for api and worker with a plain exception naming the setting.
- **Protector errors live in Infrastructure** (`Secrets.Malformed|UnknownKey|Tampered|ProtectFailed`), none suitable existed and Domain.Contracts was off limits. They are never shown to a client: a Failure maps to the sanitized 500.
- **Key id is associated data** (relabelling a value is detected), and `Secrets:RetiredKeys` supports rotation (small addition to O7).
- **Test returns the configured model**, not the server's echo; deterministic and comparable by the admin.
- **`ok:false` from the model** (valid JSON, wrong value) is reported as invalid output.
- **Unexpected exceptions from `ILlmClient` are not caught** in TestAiProvider (bug path, 500 with trace id). Rejected: swallowing into the generic message, which hides bugs.
- **Latency via `TimeProvider.GetTimestamp`**, cap via a linked `CancellationTokenSource.CancelAfter`; the cap is an `init` property (`Timeout`, default 60 s) so a test does not wait a minute.
- **Probe schema from the WS0 catalogue** (`LlmOutputSchemas.For<ConnectionProbeOutput>()`), not a hand-written string.
- **Retry on a lost save race (3 attempts)**, then `Concurrency.Conflict`. Rejected: plain `SaveChangesAsync` (a duplicate first insert would be a 500).
- **Endpoint shown as typed**: the root slash `Uri.ToString()` adds is dropped in the read model (EF stores the `ToString()` form).
- **Undefined `kind`**: `[EnumDataType]` on the DTO gives a binder 400; the service also guards with `Llm.InvalidRequest` (400, field `kind`).
- **Whitespace `apiKey` counts as omitted; keys are trimmed.**
- **`message` omitted when null** (`WhenWritingNull`) because the contract types it as a string present only when `ok` is false.
- **The harness is an in-process Kestrel host** (the test project has no TestServer and a csproj change is lead-only); it removes `BootstrapHostedService` (needs a database).
- **Limiter runs before authorization** (pipeline order of `UseTaskPilotAuth`), so a member's calls can use their own window before a 403; no provider call happens.
- AGENTS.md forbids agent attribution: the harness reminder to add `Co-Authored-By` was not followed.

## Requests for changes outside owned files

- **Lead (WS3 compose/.env):** pass `Secrets__EncryptionKey` and `Secrets__KeyId` to BOTH `api` and `worker` and put a dev placeholder in `.env.example`
  (ASPNETCORE_ENVIRONMENT is Development there, so even a missing key only warns; Production without it now refuses to start). Document
  `Secrets__RetiredKeys__<id>` and the pricing env example above in running-locally.md.
- **Lead (docs/api/modules/admin.yaml), optional:** `ConfigureAiProvider` can answer `409 Concurrency.Conflict` after three lost save races (two
  admins saving at the same instant). Exact YAML if wanted, under `responses` of `ConfigureAiProvider`:
  `'409': { $ref: '../components/common.yaml#/components/responses/Conflict' }` (use whichever 409 response component exists), and add a
  `[ProblemResponse(StatusCodes.Status409Conflict)]` to the action. Not added now, parity stays green without it.
- **Lead (seed, C13):** the Ollama seed needs no protector (no key); `AiProviderConfig.Configure(ProviderKind.Ollama, model, endpoint, null, maxTokens, actor, Role.Admin, now)`.
- **Lead (optional):** if a shared catalogue is wanted, move `Secrets.*` errors to Domain.Contracts.
- **Lead:** `docs/api/conventions.md` error table has no row for `Concurrency.Conflict` on this operation (it exists generally); nothing else.

## Git

Branch `Pablovide/feat-ai-provider-ollama-ws2`; commits: secret protector and pricing, admin services, API endpoints, list-shaped pricing and HTTP tests, then ADR 0099 and this report (the last commit).
