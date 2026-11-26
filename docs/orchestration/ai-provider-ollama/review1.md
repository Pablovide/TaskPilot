# Review 1 - cross-review of task 3.5a phase 1

**Summary: 15 findings: 0 high, 7 med, 8 low.** No way was found to make the API key appear in a response or a log. The admin gate
(401 / 403), the limiter, the 60 s cap and the M14 fixes F1, F2 and F3 (Save button) behave as described on the live stack. The med
findings are about the endpoint (logging, redirects), one 500, two secret-configuration traps and two UI defects next to F2/F3.

Reviewed: commit `a8bc222` (this worktree). The running compose project is started from the main checkout, which was at `4ed8679`
(one orchestration-docs commit later) and clean. No product file was changed. Probe scripts live outside the repository.

## Findings

| Id | Sev | Finding | Evidence | Concrete fix |
|---|---|---|---|---|
| R1-01 | med | An endpoint may carry credentials (userinfo), a path token or a query token. It is stored in plain text, returned by GET and PUT, and **written to the api log at Information**. The named client is `taskpilot-ollama\|<full URI>`, so the `IHttpClientFactory` logger category holds the whole URI. ADR 0097 and 0098 say the endpoint is never logged; it is logged on every call, credentials or not. | `OllamaHttpClientConfigurator.cs` `NameFor`; `AiProviderConfig.IsHttpUrl` checks the scheme only. Probe P2: `docker logs taskpilot-api-1` has `info: System.Net.Http.HttpClient.taskpilot-ollama\|http://svc:REVIEW1URLPASSWORD@host.docker.internal:60391/REVIEW1PATHTOKEN?key=REVIEW1QUERYTOKEN/.LogicalHandler[100]` (4 lines for one call). No `Authorization` header was sent, so userinfo does not even authenticate. | Refuse non-empty `UserInfo`, `Query` and `Fragment` with `Agents.EndpointInvalid` (domain, contract text, UI validator, tests). Name the client with a hash of the endpoint (keep a name-to-URI map for the base address) and set the log filter for `System.Net.Http.HttpClient.taskpilot-ollama` to Warning. Add a log-capture test. |
| R1-02 | med | The Ollama `SocketsHttpHandler` follows redirects. A 307 re-sends the POST body (system prompt and messages; from 3.6, task and repository content) to a second host and path chosen by whatever answers at the endpoint. A 302 makes the api GET any URL. The test then reports `ok: true`. The residual SSRF risk is also not recorded: ADR 0099 names the surface but not what stays open. | `OllamaHttpClientConfigurator.cs` (`AllowAutoRedirect` left at `true`). P2: 307 -> second server received `POST /other/internal/path?x=1`, 425 bytes, answer `ok:true`; 302 -> `GET` of the same path, answer `ok:true`. | `AllowAutoRedirect = false` (a 3xx then maps to `ProviderUnavailable`), with a wire test. Add a residual-risk paragraph to ADR 0099, "admin-trusted by design": any http(s) host is reachable, including loopback, compose services, link-local/metadata and the Docker host (P2 saved all of them); the distinct messages (404 = model not available, other = unreachable) are a coarse status oracle; the response size has no cap. |
| R1-03 | med | `ConfigureAiProvider` answers **500** for an `apiKey` inside the contract limit (2000 characters) when it is mostly non-ASCII: the base64 of the UTF-8 ciphertext does not fit `ApiKeyCiphertext nvarchar(4000)`. The unhandled `SqlException` also writes the start of the **ciphertext** to the log (not the plaintext). | P1: 900 x U+20AC -> 200; 1100 x and 2000 x -> 500 `Common.Unexpected`; 2000 ASCII -> 200. Api log: `String or binary data would be truncated ... column 'ApiKeyCiphertext'. Truncated value: 'v1:dev-1:...'`. `AiProviderConfigConfiguration.cs` (`HasMaxLength(4000)`), `ConfigureAiProviderRequest.cs`. | Allow only printable ASCII in `apiKey` (real keys are), in the DTO and `admin.yaml`: 400 with `errors.apiKey`. Add an HTTP test at 2000 characters, ASCII and non-ASCII. |
| R1-04 | med | The new troubleshooting note makes the **committed, public** encryption key the fix for a start failure that only happens outside Development. Nothing refuses that key. The compose `worker` gets no `ASPNETCORE_ENVIRONMENT`, so it always runs as Production and accepts the placeholder. | `docs/dev/running-locally.md`, Troubleshooting ("copy the `Secrets__KeyId` and `Secrets__EncryptionKey` lines ... from `.env.example`"); `.env.example` `Secrets__EncryptionKey=lGlT...`; `docker-compose.yml` `worker.environment`; status L1. | The note should say to generate a key (`openssl rand -base64 32`, or `RandomNumberGenerator.GetBytes(32)`) and use the example value only for a local Development stack. Pass `ASPNETCORE_ENVIRONMENT` / `DOTNET_ENVIRONMENT` to the worker, then refuse the known placeholder outside Development (this order, or the dev worker stops starting). |
| R1-05 | med | Settings documented for `.env` never reach the containers: `Ai__Pricing__Models__*`, `Secrets__RetiredKeys__*` (also `RateLimiting__AiProviderTest__WindowSeconds`). Compose lists variables one by one and has no `env_file`. A key rotation done as documented silently drops the old key under compose; prices are silently ignored. | `docker compose --env-file <.env.example + Ai__Pricing__Models__0__Model, Secrets__RetiredKeys__old> config \| grep -c "Ai__Pricing\|RetiredKeys"` -> `0`. `.env.example` last block; `running-locally.md`, AI section. Latent today (phase 1 never calls `Unprotect`). | Add an optional override or `env_file` for these open-ended keys on `api` and `worker`, or document that they need a `docker-compose.override.yml` and give the snippet. |
| R1-06 | med | Side effect of the F2/F3 fix: the form takes server values only on mount and after its own save. If the cached query is older than the server (another admin saved), reopening the tab refetches, "Last saved ..." updates, but **the fields keep the old values**. Save then silently overwrites the other change, and "Test connection" tests a configuration other than the one shown. Also, anything typed while a save is in flight is discarded by the success reset. | `AiProviderTab.tsx` `useState(() => initialValues(provider))`. Probe U2: after a remote change and 31.5 s (`staleTime` 30 s), remount GET 200, header shows the remote `updatedBy`, fields `qwen2.5:0.5b` / `100000`, server `changed-elsewhere:1b` / `777`. U1: `123456` typed during a delayed save -> `100000`. | Keep the form mounted, but when `provider.updatedAt` differs from the value the form was built from and the form is not dirty, reset it (state adjustment during render); if dirty, show "changed elsewhere, reload". Set the fields `readOnly` while saving. Add both cases to the UI spec. |
| R1-07 | med | F3 is fixed for Save only. "Test connection" still uses `disabled={... \|\| test.isPending}`: pressing it with the keyboard drops focus to `<body>` for the whole test (up to 60 s) and after it. The next Tab landed on the toast's "Dismiss message". | `AiProviderTab.tsx`, test button. U1: `before Test Enter: button "Test connection"`, `while testing focus: <body>`, `after test focus: <body>`, `next Tab: "Dismiss message"`. The keyboard E2E does not assert focus after Enter. | Same pattern as Save: `aria-disabled={test.isPending}` and ignore clicks while pending (keep `disabled` only for `!provider`). Assert `toBeFocused()` after the result. |
| R1-08 | low | A model name Ollama rejects as invalid (`qwen2.5 0.5b`, `bad model!`) is reported as "The AI provider could not be reached. Check the endpoint..." although the server answered at once. It sends the admin to the wrong field. | P4 (latency 2 ms and 0 ms); api log: `not recognized ... exception OllamaException`. `LlmExceptionMapper.FromMessage`. | Map "invalid model name" to `ModelNotAvailable`; consider mapping any other untyped `OllamaException` (the server did answer) to the generic message instead of unreachable. Wire test. |
| R1-09 | low | `LlmFailure.Detail` can hold model-controlled text. For an undeclared property the violation path includes the property name the model sent, while the docs say violations never contain model text and are safe to log (3.6 will rely on it). | `LlmSchemaValidator.CheckObject`: `new LlmSchemaViolation(Member(path, property.Name), "the property is not allowed.")`; ws0-report "Messages in a violation never contain the model text". | Report the parent path with "an undeclared property is not allowed". Check that the binder's `exception.Path` fallback cannot do the same. Test with a secret-looking property name. |
| R1-10 | low | `model` accepts control characters, and it is logged raw, so a log line can be forged (admin only). | P3: `"model":"x\nfail: forged log line"` -> 200; the api log shows a separate line `fail: forged log line`. | Reject control characters in `AiProviderConfig.Validate` (`Agents.ModelRequired` or a new error), as `displayName` already does per the contract. |
| R1-11 | low | Smaller accessibility gaps in the tab: (a) after a failed client validation focus stays on Save and nothing is announced; (b) a failed save is announced twice (form `role="alert"` and the danger toast); (c) the `aria-disabled` Save looks exactly like the enabled one (only the label changes). | U1: `validation focus: button "Save"`, no new live-region text; forced 409: the same text in two `alert` regions; computed style idle and saving: same background, colour, cursor, opacity. | Focus the first invalid field; keep one of the two failure announcements; add `aria-disabled:` variants to `Button`. |
| R1-12 | low | The `extra_hosts: host.docker.internal:host-gateway` added for one E2E test is in the base compose file. On Linux it gives the api of every stack a route to host services (see R1-02). Only `api` has it, so a host-run Ollama could pass the test and later fail from the `worker`. | `docker-compose.yml` `api.extra_hosts`. | Move it to a small override that only `e2e-ai` (and a Linux developer who needs it) loads. If host Ollama is a supported setup, give both services the entry and document it. |
| R1-13 | low | Docs differ from code. ADR 0101 still says the form is keyed by `updatedAt` (removed in M14). ADR 0096 still gives `Ai__Pricing__<model>__...`. ADR 0102 still says the extra host is needed "before that test is enabled". `ai-layer.md` places pricing in "Domain.Impl / WS2" (it is in Infrastructure.Impl) and says no prompts "above Debug" (none are logged at all). ADR 0097/0098 endpoint claim: R1-01. C17 says no Figma frame exists, but frame `06` (`2:485`) of file `FdNbFTbitQzgb2yh0j5qzQ` has an `aiProvider` panel (`2:618`). | `0101-admin-ai-provider-tab.md:17`, `0096-...:25`, `0102-...:42`, `ai-layer.md:63`; Figma screenshot of `2:485`. | Edit those lines; record the frame comparison (see UI below) instead of "no frame". |
| R1-14 | low | The endpoint does not round-trip: it is stored through `Uri.ToString()`, which unescapes. | P3: `.../a%23b%20c` -> GET `http://ollama:11434/a%23b c`. `AiProviderReadModel.FormatEndpoint` and the EF `Uri` conversion. | Persist and return `OriginalString` (trimmed) or `AbsoluteUri`; test an escaped path. |
| R1-15 | low | "Last saved ... by 9c432616-9240-4c59-8b95-2bf1fb21bd10." shows a raw id to the user (WS4 left this to review 1). | `screens/ai-provider-saved.png`; `AiProviderTab.tsx`. | Add `updatedByDisplayName` to the contract (as the activity DTO does with `actorDisplayName`), or drop "by ..." until then. |

## Checked with no finding

- **a. Contract.** `MeaiLlmClient` makes one `GetResponseAsync` call and adds no retry or resilience handler (redirects: R1-02). Order is
  strict parse, validate, bind. The strict options match O3/ADR 0095. The golden files match the records (golden tests pass; the seven
  files were read). Only `TaskPilot.Infrastructure.Impl.csproj` references `Microsoft.Extensions.AI*` / `OllamaSharp` directly. Lock
  files: `Direct` there, `CentralTransitive` only in Api, Worker and Api.Tests, absent from all Domain projects and
  Infrastructure.Contracts. A convention test covers the Domain assemblies.
- **Coverage count.** 64 operations, 18 `NotImplementedYet`, so 46/64 in `coverage.md` is right; O11's "expected 47/64" was wrong.
  ADR index rows 0094-0102 exist. The conventions rows match `LlmErrors` and `Agents.ProviderNotConfigured`.
- **b. Protector.** By reading: 12-byte random nonce per call, 16-byte tag, version and key id as associated data, retired keys, failures
  as values with no value echoed, fail-fast outside Development. Note: the Development ephemeral-key warning is logged when the protector
  is first resolved, not at startup, so a host that never resolves it (the Worker today) never logs it.
- **b. Key leakage.** A canary key was sent in a valid Commercial PUT, followed by GET and Test, and in invalid bodies (bad kind, kind 7,
  broken JSON, unknown property, zero max tokens, blank model, no endpoint). No response echoed it. `docker logs` of api and worker: 0 hits
  for the canary, `sk-e2e` and the encryption key (R1-03 is the one ciphertext fragment).
- **c. Robustness.** 12 parallel PUTs: 7 x 200, 5 x 409 `Concurrency.Conflict`, no 500. A hanging provider gives `ok:false` unreachable at
  60.0 s, both direct and through `:3000` (F1 confirmed). Commercial answers "not supported yet". Ollama stopping mid-run, from the code
  only: a refused or reset connection or a body read error ends in `Llm.ProviderUnavailable` (typed, or through the unrecognized
  fallback); a stall ends at the linked timeout; caller cancellation propagates.
- **Phase 2 note (not counted).** The client cache key has no API key, the Worker is never invalidated, and the cache is cleared before
  the save commits. Harmless for Ollama; the commercial adapter must not capture a key in a cached client without addressing this.
- **M14.** F1: confirmed above. F2: the success toast appears. F3: focus stays on Save (rest: R1-06, R1-07). CI `e2e-ai`: read against
  `e2e`; it sets `E2E_AI=1`, pulls the model and tears down with the profile. No defect seen by reading. `extra_hosts` works here (R1-12).
- **d. UI.** The four screenshots use the existing admin layout, tabs and form anatomy. Figma MCP worked: the only AI provider design is
  the low-fi, read-only panel inside "06 - Project settings" with Provider, Model and "API key (commercial only)". The tab has those three
  (key hidden for Ollama) plus Endpoint and Max tokens, which O10 requires; the different placement follows O10. Tab order is panel,
  Provider, Model, Endpoint, Max tokens, Save, Test connection; Shift+Tab goes back. Busy and result text reach the `role="status"`
  region. No horizontal scroll at 390 px. Raw-colour / arbitrary-value grep over `web/src` (`.ts`, `.tsx`): 0 hits. Timeline chip: read
  `describeActivityChip` and the component; matches O9 / ADR 0101.
- **e. Seed.** It runs only with `Seed:DemoData=true` and `Seed:AiProvider=ollama`, and never overwrites a configuration.

## NOT RUN

| Check | Reason |
|---|---|
| Api and worker without the `ai` profile (runtime) | Stack changes are forbidden. The brief names WS5's run as evidence, but `ws5-report.md` says "Stack without the `ai` profile: NOT RUN" (only the spec skip path). By reading, no service depends on `ollama`. Phase 7 should run it or record the gap. |
| Ollama stopped during a call (live) | `docker compose stop` is forbidden; reasoned from the code (see c). |
| CI `e2e-ai` job | Nothing is pushed. |
| Full Playwright suite; web lint / typecheck / build | Not asked by the brief; no `node_modules` in this worktree. |
| Timeline chip in a browser | No phase-1 code writes an entry with a model or cost. |
| Provider 429 and context-too-large against real Ollama | Cannot be provoked safely; covered only by replayed tests. |

## Probe log

Automated checks (this worktree): `dotnet build TaskPilot.slnx -c Release` 0 warnings, 0 errors; `dotnet format --verify-no-changes`
exit 0; `dotnet test` Domain 1501 passed, Api 376 passed and 9 skipped; then LiveOllama against `http://localhost:11434`,
`qwen2.5:0.5b`: 9/9 passed.

Requests go to `http://localhost:8080/api/v1` unless noted. "AP" = `/admin/ai-provider`.

| Probe | Request | Result |
|---|---|---|
| P1 | anonymous GET / PUT AP, POST AP/test | 401 / 401 / 401 `Auth.Unauthenticated` |
| P1 | member GET / PUT / test | 403 / 403 / 403 `Auth.AdminRequired` |
| P1 | PUT Commercial with canary key; GET; Test; PUT Ollama | 200 (`hasApiKey`, no key); 200; 200 `ok:false` not supported yet; 200 |
| P1 | PUT kind `"Nope"`, kind 7, numeric `apiKey`, broken JSON, `maxTokensPerRun` 0, blank model, no endpoint, 2001-char key | all 400 with the field or domain code |
| P1 | PUT with an unknown property | 200 (property ignored, although the schema says `additionalProperties: false`) |
| P1 | endpoint `file:`, `ftp:`, `gopher:`, `javascript:`, `ollama:11434`, `/relative`, `//ollama:11434`, `http://`, plain text | all 400 `Agents.EndpointInvalid` |
| P1 | `apiKey` 900 / 1100 / 2000 x U+20AC; 2000 ASCII | 200 / 500 / 500; 200 (R1-03) |
| P2 | PUT redirector (307, then 302) + Test | 200 + 200 `ok:true`, second host reached (R1-02) |
| P2 | PUT URL with userinfo, path and query token; GET; Test | 200; 200 echoes it; 200 `ok:true`; logged (R1-01) |
| P2 | `169.254.169.254`, `localhost:8080`, `rabbitmq:15672`, `sqlserver:1433`, `*.invalid`, `https://ollama:11434`, `web:3000`, `[::1]:1`: PUT + Test | PUT 200 each; Test 200 `ok:false` unreachable, 1-66 ms |
| P2 | hanging server; Test direct and via `:3000` in parallel | 200 unreachable at 60000 ms; 200 unreachable at 60006 ms |
| P2 | 7 x Test with a fresh admin; then another admin | 1-5: 200; 6-7: 429 `Http.TooManyRequests`, `Retry-After=60`; other admin 200 |
| P3 | 12 concurrent PUT | 200 x 7, 409 x 5 |
| P3 | model 200 / 201 chars; model with newline + Test; endpoint over 2048; escaped path | 200 / 400; 200 + 200 `ok:false`; 400; 200 (R1-10, R1-14) |
| P4 | Test with model `qwen2.5 0.5b`, `bad model!` | 200 `ok:false` unreachable (R1-08) |
| U1, U2 | Playwright (outside the repo, `:3000`): keyboard walk, forced 409 and delayed requests by interception, remote change + remount | R1-06, R1-07, R1-11 |

**State left on the stack.** The provider is back to Ollama `qwen2.5:0.5b`, `http://ollama:11434`, 100000 tokens. The stored (unused,
write-only) key is now a fake probe value. The `review1-*` administrators created by the probes were deactivated with 200.
