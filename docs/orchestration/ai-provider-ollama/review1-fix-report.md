# Review 1 fixes - backend report

Task 3.5a, phase 6 cycle 1. Branch `Pablovide/feat-ai-provider-ollama-review1-fix`. Fixed: R1-01, R1-02, R1-03, R1-04, R1-08, R1-09,
R1-10, R1-14. No package added, no migration, no push.

**Merge note:** with R1-04 the compose `worker` refuses to start with the `.env.example` key until it gets the environment name (request 1).

## Findings

### R1-01 endpoint secrets and logging
- `AiProviderConfig` refuses user-info, query and fragment (a lone `?` or `#` too) with `Agents.EndpointInvalid`.
- New message: **"The endpoint must be an absolute http or https URL without credentials, query or fragment."**
- The named client is now `taskpilot-ollama-<first 16 bytes of SHA-256 of the normalized URI, hex>`; a name-to-URI map in
  `OllamaHttpClientConfigurator` gives the base address.
- `System.Net.Http.HttpClient.taskpilot-ollama` is `Warning` in the Api and Worker `appsettings.json` (a prefix rule, so it covers every
  client; the Development files merge over it and keep it).
- Files: `AiProviderConfig.cs`, `AgentErrors.cs`, `OllamaHttpClientConfigurator.cs`, both `appsettings.json`, `admin.yaml`.
- Tests: domain rules and HTTP 400; `OllamaEndpointSafetyTests` runs the real `AddAi` client with each shipped `appsettings.json` (a
  reachable and an unreachable call) and finds neither the path nor the host in any category, message or exception. A control test at
  `Trace` shows that the capture does see the URI without the filter and that the categories never hold it.
- DECISION: the path stays allowed (reverse-proxy prefixes). It is still stored and returned.
- Limits: `IHttpClientFactory` also opens a log scope with the request URI. Scopes are printed only with `IncludeScopes` (off here) and
  the test does not cover them. A deployment that lowers this category's level gets the URI again. A row saved before this change with
  credentials or a query is still stored and returned by GET until someone saves a valid endpoint.

### R1-02 redirects
- `AllowAutoRedirect = false`. `LlmExceptionMapper` maps any 3xx to `Llm.ProviderUnavailable` from the status alone, so a reason phrase
  chosen by the server cannot change the class.
- Tests: `ARedirectIsNotFollowedAndIsProviderUnavailable` (301, 302, 307, 308) through the registered handler against two loopback
  servers; the second one gets 0 requests.

### R1-03 API key
- `[RegularExpression("^[!-~]+$")]` (0x21-0x7E) with a fixed message, max stays 2000; same `pattern` in `admin.yaml`.
- The longest value (2000 characters, 64-character key id) fits `nvarchar(4000)`.
- Tests: HTTP 201 then 200 at 2000 printable ASCII characters; 400 on `errors.apiKey` for non-ASCII (2000, 1100, 1), inner and leading
  space, newline, DEL and 2001 characters; protector worst-case length.
- DECISION: the rule sits in the DTO only, its single entry point. Surrounding spaces, trimmed before, are now a 400.

### R1-04 public placeholder key
- Outside Development the startup throws when the active key equals the `.env.example` placeholder (compared as bytes). The message says
  to generate a key (`openssl rand -base64 32`) and does not echo it. File: `SecretsServiceCollectionExtensions.cs`.
- Tests: Production, Staging and no environment fail; Development works; the constant equals the `.env.example` line.
- DECISION: the placeholder is still accepted under `Secrets:RetiredKeys` (decrypt only), so values written with it can survive a rotation.

### R1-08 error classes
- "invalid model name" maps to `Llm.ModelNotAvailable`.
- DECISION: any other `OllamaException` that no more specific rule matches maps to `Llm.InvalidRequest` (the server refused the request),
  shown by TestAiProvider as "The connection test failed.". No new code. Status-based mapping of `HttpRequestException` is unchanged
  apart from 3xx.
- Tests: wire tests (400 and 404 invalid name; the former "other client error is unavailable" test now expects `InvalidRequest`). New
  live test: real Ollama answers HTTP 400 `{"error":"invalid model name"}` for `bad model!`, mapped to `ModelNotAvailable`.
- Also fixed: the `HttpClient` factory inside `LiveOllamaTests` read the URI from the client name; it uses `TryGetEndpoint` now.

### R1-09 model text in violations
- An undeclared property is reported on the parent path: "an undeclared property is not allowed.".
- The binder fallback could leak too (`exception.Path` can hold a model-chosen name). `LlmSchemaValidator.DeclaredPath` keeps only the
  prefix made of declared property names and array indexes.
- Tests: secret-looking names through the parser, including one with `.` and `[0]`, and the binder fallback with an open schema; three
  existing path assertions now expect the parent.

### R1-10 control characters
- DECISION: new code `Agents.ModelInvalid`, **"The model name cannot contain control characters."**, field `model` (reusing
  `ModelRequired`, "cannot be empty", would mislead). Checked after trimming, so surrounding newlines are still trimmed away.
- Endpoint control characters answer `Agents.EndpointInvalid`.
- DECISION: U+2028 and U+2029 are refused as well (log viewers break lines on them).
- Tests: domain (configure and update) and HTTP 400.

### R1-14 round-trip
- DECISION: `OriginalString` of the trimmed text, stored and returned. `AbsoluteUri` can grow when it escapes and exceed 2048, and it
  rewrites what was typed.
- The EF mapping has an explicit converter (the default uses `ToString()`) and an ordinal comparer, because `Uri` equality would not save
  a change of spelling only. Same column, so no migration.
- Behaviour change: a typed trailing slash is now kept. A host-only row saved before this change was stored with an added `/` and is
  returned with it until saved again.
- Tests: `a%23b%20c` through HTTP and the command service; `AiProviderEndpointMappingTests` (converter and comparer from the EF model; no
  database round trip).

### Conventions table
No change: `docs/api/conventions.md` has no row with the endpoint text, nor rows for the other `Agents.*` configuration validation codes.
`Agents.ModelInvalid` is listed in `admin.yaml`.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (in `src/`) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain 1527 passed; Api 409 passed, 10 skipped (LiveOllama); 0 failed |
| `TASKPILOT_OLLAMA_URL=http://localhost:11434 dotnet test TaskPilot.Api.Tests -c Release --no-build --filter Category=LiveOllama` | 10/10 passed (`qwen2.5:0.5b`, an Ollama already running; only requests sent) |
| `npx @redocly/cli@latest lint docs/api/openapi.yaml` (2.84.0) | valid |
| `bundle` to YAML and `--ext json`, compared with the committed bundle and `Fixtures/openapi.bundled.json` | identical |
| New tests against the old code | NOT RUN |
| Web lint/typecheck/build, Playwright, compose stack rebuild | NOT RUN (not owned; the lead owns the stack, so the running api does not have these fixes) |

## Requests for the lead

1. `docker-compose.yml` `worker.environment`: pass `ASPNETCORE_ENVIRONMENT` (and/or `DOTNET_ENVIRONMENT`). Check any other place that
   runs Api or Worker outside Development with the `.env.example` key.
2. `web/src/components/admin/AiProviderTab.tsx:16` `ENDPOINT_INVALID`: use the new R1-01 message. The validator must also refuse
   user name or password, any `?` or `#` and control characters. Check the raw text: `new URL("http://h?").search` is empty and `new URL`
   silently removes tabs and newlines.
3. `web/e2e/admin-ai-provider.spec.ts:191` expects the old message.
4. UI, optional: show `Agents.ModelInvalid` on the model field (the server puts it in `errors.model`). Phase 2: the `apiKey` field
   should say printable ASCII without spaces.
5. ADR 0099: residual-risk paragraph (redirects are no longer followed), the ASCII key rule, the refused placeholder.
6. ADR 0097/0098 and `ai-layer.md`: hashed client name and Warning filter; mapping of 3xx (unavailable), "invalid model name" (model not
   available) and other Ollama server errors (`InvalidRequest`).
7. ADR 0095: an undeclared property is reported on the parent path.
8. `docs/dev/running-locally.md` troubleshooting: generate a key (`openssl rand -base64 32`); the example value works only in Development.
