# WS0 report - Foundation: ports, schemas, validator, R12 fields, contract

Agent: Claude Code. Branch `Pablovide/feat-ai-provider-ollama-ws0` (worktree `feat-ai-provider-ollama-ws0`). Never pushed.

## Summary

Built everything WS1-WS4 consume: the provider-neutral port change (`LlmResult<T>` + `LlmFailure`), four new errors, `ILlmPricing`, the
strict `LlmJson.Options`, the generated schema catalogue with golden files, the schema validator and a one-call `LlmOutputParser`, the R12
fields end to end (domain, EF configuration, read model, DTO, contract), the TestAiProvider message constants, the contract changes
(re-bundled, lint 0/0, fixture regenerated), the `ai-layer.md` rewrite and ADRs 0094-0096. No adapter, service, controller or screen.

## Files

- Domain.Contracts: `Agents/Llm/{ILlmClient,LlmCompletion,LlmErrors}.cs` (changed); new `LlmResult.cs`, `LlmResultOfT.cs`, `LlmFailure.cs`,
  `ILlmPricing.cs`, `ConnectionProbeOutput.cs`; new `Agents/Llm/Schemas/{LlmJson,LlmOutputSchemas,LlmSchemaValidator,LlmSchemaViolation,
  LlmOutputParser,LlmParseResult,LlmParseResultOfT,ScoreJsonConverter,FlagsEnumJsonConverter}.cs`; new `Agents/Providers/AiProviderTestMessages.cs`;
  `Agents/AgentErrors.cs` (+`ProviderNotConfigured`); `Tasks/TaskErrors.cs` (+2 codes); `Tasks/Activity/ActivityEntry.cs`;
  `Tasks/Queries/ActivityEntryReadModel.cs`.
- Infrastructure.Impl: `ActivityEntryConfiguration.cs`, `Queries/TaskReadStore.cs` (the two fields only). Api: `ActivityEntryDto.cs`,
  `TaskDetailMappings.cs`.
- Tests (Domain.Tests): `Agents/Llm/{LlmErrorsTests,LlmResultTests,RepoPaths}.cs`, `Agents/Llm/Schemas/{LlmJsonTests,LlmOutputSchemasTests,
  LlmSchemaValidatorTests}.cs`, `Tasks/Activity/ActivityEntryTests.cs`, `Common/Conventions/DependencyConventionTests.cs`; fixed
  `LlmContractTests.cs`, `TaskQueriesTests.cs`.
- Docs: `docs/architecture/ai-schemas/*.schema.json` (7), `docs/architecture/ai-layer.md`, `docs/api/modules/{admin,tasks}.yaml`,
  `docs/api/conventions.md`, `docs/api/dist/openapi.bundled.yaml`, `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json`, ADRs 0094-0096.

## Decisions implemented

O2 (SDK isolation test), O3 (client contract: one attempt, error mapping, cancellation), O4 (generated schemas, golden files), O9 (R12
fields, pricing port), O11 (contract, conventions, ai-layer.md, vendor question), C4 (placement), C5 (`UsageEstimated`), C6 (failure
metadata), C7 (errors), C8 (messages), C9 (fields). ADR 0094 / 0095 / 0096.

## API for WS1/WS2/WS4 (binding)

All in `TaskPilot.Domain.Contracts`.

### Result and failure (namespace `TaskPilot.Domain.Agents.Llm`)

```csharp
interface ILlmClient { Task<LlmResult<T>> CompleteAsync<T>(LlmRequest request, CancellationToken cancellationToken); }   // CHANGED return type
sealed record LlmCompletion<T>(T Value, string RawText, TokenUsage Usage, string Model, bool UsageEstimated = false);    // + UsageEstimated (C5)

static class LlmResult {                                   // factories
    static LlmResult<T> Success<T>(LlmCompletion<T> completion);
    static LlmResult<T> Fail<T>(LlmFailure failure);
    static LlmResult<T> Fail<T>(DomainError error);        // = Fail<T>(LlmFailure.Of(error))
}
sealed class LlmResult<T> {
    bool IsSuccess, IsFailure;
    LlmCompletion<T> Completion;                           // throws InvalidOperationException on a failure
    LlmFailure Failure;                                    // throws on a success
    DomainError Error;                                     // = Failure.Error
    Result<LlmCompletion<T>> ToResult();                   // drops metadata
}
sealed record LlmFailure {
    DomainError Error; string? RawText; string? Detail; TokenUsage? Usage; string? Model; bool UsageEstimated;
    static LlmFailure Of(DomainError error);               // no payload; throws for null / DomainError.None
    static LlmFailure InvalidOutput(string rawText, string detail, TokenUsage? usage, string? model, bool usageEstimated = false);
}
```

Rules for WS1: `Llm.InvalidOutput` MUST be built with `LlmFailure.InvalidOutput(rawText, violation.ToString(), usage, model, estimated)` (RawText and Detail
only exist for it); every other failure uses `LlmResult.Fail<T>(LlmErrors.X)`, and may attach nothing else. When the provider answered
and the output was bad, pass the `usage`/`model` you have. Cancellation: let `OperationCanceledException` propagate.
`ILlmClientFactory` is unchanged. `LlmOutputSchema` is unchanged.

### Errors

| Error | Code | Type | Description |
|---|---|---|---|
| `LlmErrors.ModelNotAvailable` | `Llm.ModelNotAvailable` | Failure | The configured model is not available on the LLM provider. |
| `LlmErrors.ContextTooLarge` | `Llm.ContextTooLarge` | Failure | The request is too large for the context window of the configured model. |
| `LlmErrors.ProviderNotSupportedYet` | `Llm.ProviderNotSupportedYet` | Failure | `The commercial provider arrives in phase 2 of task 3.5a` |
| `AgentErrors.ProviderNotConfigured` | `Agents.ProviderNotConfigured` | NotFound | No AI provider has been configured yet. |
| `TaskErrors.ActivityModelInvalid` | `Tasks.ActivityModelInvalid` | Validation | model empty or over 200 |
| `TaskErrors.ActivityCostInvalid` | `Tasks.ActivityCostInvalid` | Validation | cost negative or over decimal(18,6) range |

### TestAiProvider messages (`TaskPilot.Domain.Agents.Providers.AiProviderTestMessages`, `const string`)

| Constant | Exact string | Use for |
|---|---|---|
| `Unreachable` | `The AI provider could not be reached. Check the endpoint and that the server is running.` | `Llm.ProviderUnavailable` |
| `ModelNotAvailable` | `The configured model is not available on the AI provider.` | `Llm.ModelNotAvailable` |
| `InvalidOutput` | `The AI provider answered, but not in the expected format.` | `Llm.InvalidOutput` |
| `RateLimited` | `The AI provider is rate limiting requests. Try again later.` | `Llm.RateLimited` |
| `NotSupportedYet` | `The commercial provider arrives in phase 2 of task 3.5a` (no final period) | `Llm.ProviderNotSupportedYet`; also the description of that error |
| `Generic` | `The connection test failed.` | everything else (`ContextTooLarge`, `InvalidRequest`, unknown) |

`admin.yaml` `AiProviderTestResult.message` lists all six in its description and as an `enum`; a Domain test asserts every constant appears in
admin.yaml. WS4 shows `message` as is; WS5 asserts these strings. `message` is present only when `ok` is false.

### Pricing port

```csharp
interface ILlmPricing { decimal? EstimateCostUsd(ProviderKind kind, string model, TokenUsage usage); }   // namespace Agents.Llm
```
null = unknown price. Rule for WS2's implementation: `ProviderKind.Ollama` always returns `0m`; others use
`Ai__Pricing__<model>__InputPerMTokUsd` / `OutputPerMTokUsd` per million tokens, null when absent. Result must satisfy the activity range (0 .. 999,999,999,999.999999).

### JSON options, schemas, validator, parser (namespace `TaskPilot.Domain.Agents.Llm.Schemas`)

```csharp
static class LlmJson { static JsonSerializerOptions Options; static JsonDocumentOptions DocumentOptions; }   // read-only, strict (ADR 0095)
static class LlmOutputSchemas {
    static LlmOutputSchema For<T>();                                     // AnalystOutput, PlannerOutput, ArchitectOutput, ImplementerOutput,
                                                                         // ReviewerOutput, TesterOutput, ConnectionProbeOutput; ArgumentException otherwise
    static IReadOnlyDictionary<string, LlmOutputSchema> ByName;          // "analyst-output" ... "connection-probe-output"
}
static class LlmSchemaValidator {
    static LlmSchemaViolation? Validate(LlmOutputSchema schema, JsonElement instance);
    static LlmSchemaViolation? Validate(string jsonSchema, JsonElement instance);
}
sealed record LlmSchemaViolation(string Path, string Message);          // ToString() = "$.questions[1]: expected string but found number."
static class LlmOutputParser { static LlmParseResult<T> Parse<T>(string rawText, LlmOutputSchema schema); }
sealed record LlmParseResult<T> { bool IsSuccess; T Value; LlmSchemaViolation? Violation; }   // factories in static LlmParseResult
sealed record ConnectionProbeOutput(bool Ok);                            // namespace Agents.Llm; TestAiProvider's probe, schema `{ok: boolean}`
```

WS1 flow: take the answer text, `var parsed = LlmOutputParser.Parse<T>(text, request.OutputSchema);` and on `!IsSuccess` return
`LlmFailure.InvalidOutput(text, parsed.Violation!.ToString(), usage, model, estimated)`. `Parse` throws `ArgumentException` when
`schema.OutputType != typeof(T)` (a caller bug). Wire format: camelCase; enums camelCase strings (`"pass"`, `"bounce"`, `"blocked"`); `Score` plain integer
in {1,2,3,5,8,13}; **`ReviewFindingKinds` is an array of camelCase names** (`["design","pattern"]`, `[]` = none; repeated or unknown name refused). No
markdown-fence stripping. Messages in a violation never contain the model text, so they are safe to log; `RawText` is not.

The exact generated schemas are the golden files in `docs/architecture/ai-schemas/` (send `LlmOutputSchema.JsonSchema` verbatim to
`ChatResponseFormat.ForJsonSchema`). Regenerate: `TASKPILOT_UPDATE_GOLDEN=1 dotnet test src/TaskPilot.Domain.Tests -c Release --filter LlmOutputSchemasTests`.

### Activity (R12)

```csharp
ActivityEntry.Create(TaskItemId, Actor, ActivityType, string? data, TokenUsage? tokenUsage, DateTimeOffset now)                       // unchanged
ActivityEntry.Create(TaskItemId, Actor, ActivityType, string? data, TokenUsage? tokenUsage, string? model, decimal? estimatedCostUsd, DateTimeOffset now) // NEW
ActivityEntry.Model (string?, max 200 = ModelMaxLength), ActivityEntry.EstimatedCostUsd (decimal?, 0..EstimatedCostMax)
ActivityEntryReadModel(..., DateTimeOffset OccurredAt, string? Model, decimal? EstimatedCostUsd)                                       // two new trailing params
ActivityEntryDto(..., string ActorDisplayName, string? Model, decimal? EstimatedCostUsd)                                                // JSON: model, estimatedCostUsd (always present, null today)
```
EF: `Model nvarchar(200) NULL`, `EstimatedCostUsd decimal(18,6) NULL`, check constraint `CK_ActivityEntries_EstimatedCostUsd`
(`[EstimatedCostUsd] IS NULL OR [EstimatedCostUsd] >= 0`). **Lead: the migration must add these two columns and the check.** WS4: contract fields are
`model` (string|null) and `estimatedCostUsd` (number|null), both `required` in `ActivityEntry`.

### Contract status codes WS2 must declare at runtime

Runtime still declares 501 on all three (WS0 did not touch controllers); the contract has none. WS2 must, with `[ProblemResponse]`:
`GetAiProvider` 200, 401, 403, 404, 429 (drop 501); `ConfigureAiProvider` 200, 201, **400** (add), 401, 403, 429 (drop 501); `TestAiProvider` 200, 401, 403, 404, 429
(drop 501). Contract: TestAiProvider 429 is `Http.TooManyRequests`, limiter "per admin, 5 per minute" (described in admin.yaml).

## Tests added

Domain.Tests (1448 total, all green): errors (one test per new error, uniqueness, message constants, messages-vs-admin.yaml), `LlmResult`/`LlmFailure`,
`LlmJson` (round trip of every contract, Score integer, enums, flags, strict binding, malformed text, no echo), `LlmOutputSchemas`
(catalogue, golden files x7, orphan check, closed/required, Score/flags shape), validator (required, enum, nested, array items, nullable, extra,
wrong type, integer, numeric enum), ActivityEntry factory overload (8 cases), SDK isolation convention test.

## Verification

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` (from `src/`) | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1448/1448, Api.Tests 225/225, 0 skipped |
| `npx @redocly/cli@latest lint docs/api/openapi.yaml` | valid, 0 errors, 0 warnings |
| bundle yaml + `--ext json` | regenerated; JSON copied to `src/TaskPilot.Api.Tests/Fixtures/openapi.bundled.json` (the temporary `dist/openapi.bundled.json` was removed, only the yaml is committed) |
| Authorization parity, runtime-vs-contract parity (in Api.Tests) | green |
| `web/` commands, Playwright suite | NOT RUN: WS0 touches no web file and no stack was started |

Only a live SQL Server proves: the EF mapping (`HasPrecision(18,6)`, the check constraint, `TaskReadStore` projection of `Model`/`EstimatedCostUsd`; the
projection uses plain member access, no value-object `.Value` in a predicate) and that the migration matches the model snapshot. The lead's migration will show it.

## DECISION items

- **DECISION C6: new result type `LlmResult<T>`/`LlmFailure`, not `Result<LlmCompletion<T>>`.** Why: a `DomainError` cannot carry raw text or usage; changing the shared `Result` affects every module. Rejected: exceptions for failures; a failure record hidden in the error `Description`.
- **DECISION: `ConnectionProbeOutput` is a 7th catalogue entry.** Why: TestAiProvider needs a typed one-property schema (`{ "ok": true }`, O8) and a hand-written schema would bypass the golden files. Rejected: a private record in WS2.
- **DECISION: validation runs on the raw `JsonElement` before binding.** Why: exact failing path, and the same check serves any provider; binding with the strict options then acts as a second guard. Both reject an extra property.
- **DECISION: flags enums are an array of camelCase names.** Why: clearest for a model, no undefined combinations; `none` has no name (empty array). Rejected: integer bitmask, comma-separated string.
- **DECISION: `LlmOutputParser`/`LlmParseResult` added** (not in the brief) so WS1 cannot wire parse, validate and bind in the wrong order.
- **DECISION: no markdown-fence stripping.** Strict per O3; retry (3.6) handles it; evaluation may change it.
- **DECISION: new `LlmFailure` carries `Usage`/`Model`** so tokens spent on an invalid output are not lost.
- **DECISION: cost validation range** is `decimal(18,6)`: negative or over 999,999,999,999.999999 is `Tasks.ActivityCostInvalid`; scale over six decimals is not rejected (SQL rounds). Empty or whitespace model is `Tasks.ActivityModelInvalid` (null is allowed).
- **DECISION: `model` and `estimatedCostUsd` are `required` in the contract** (always serialized, null when absent), consistent with `tokenUsage`.
- **DECISION: schema file names are kebab-case type names** (`analyst-output.schema.json`).
- **DECISION: `ILlmPricing` is documented only** (no test of the interface itself); its implementation tests are WS2's.
- The brief says to remove `501` from the three operations: admin.yaml no longer had any (already absent at base); nothing to remove in the contract. The runtime still declares it (WS2).
- coverage.md untouched (lead). conventions.md: new rows for `Agents.ProviderNotConfigured` (reworded), the `Llm.*` family (not HTTP codes) and the two activity codes.
- Commit trailers: AGENTS.md forbids agent attribution; the harness reminder to add `Co-Authored-By` was not followed.

## Requests for changes outside owned files

- **Lead (migration, C9):** add `Model nvarchar(200) NULL`, `EstimatedCostUsd decimal(18,6) NULL` to `tasks.ActivityEntries` and `CK_ActivityEntries_EstimatedCostUsd`; refresh the model snapshot.
- **Lead (coverage.md):** `Agents.ProviderNotConfigured` and R12 are now done in the domain; prune the "Domain changes requested" list when 3.5a lands.
- **WS2:** controller attributes as listed above; limiter policy for TestAiProvider; `ILlmPricing` implementation.
- **WS1:** use `LlmResult`/`LlmFailure`/`LlmOutputParser`; there is no other caller of the old `ILlmClient` signature.
- **WS4:** add `model` / `estimatedCostUsd` to the activity client type.

## Git

Branch `Pablovide/feat-ai-provider-ollama-ws0`; commits: `df0d0a3` (code and tests), `34a82ca` (contract and bundle), `80f4a22` (ai-layer, ADRs, golden files), plus the report commit that follows this file.
