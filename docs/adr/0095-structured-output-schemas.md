# ADR 0095 - Structured output schemas

- Status: Accepted
- Date: 2026-11-24
- Implements: O3, O4, C4 of task 3.5a (`docs/orchestration/ai-provider-ollama/contract.md`)
- Relates to: [0094](0094-provider-neutral-llm-client-contract.md), `docs/architecture/ai-layer.md`, `docs/architecture/ai-schemas/`

## Context

Each agent stage returns one of six records (`AnalystOutput` ... `TesterOutput`). The provider must be told the JSON schema (Ollama's
`format`), and what comes back must be parsed and validated strictly: a small local model is exactly the kind that omits a field or adds
one. A hand-written schema next to a record drifts. The adapter (Infrastructure.Impl) and the stages (Domain.Impl, 3.6) both need the same
schemas and options, and Infrastructure.Impl references only Domain.Contracts.

## Decision

- **Generated, not written.** Each schema is generated once from the C# record with `JsonSchemaExporter` (built into .NET 10) over the
  shared `LlmJson.Options`, then adjusted by a transform: every non-nullable property is `required`, every object is closed
  (`additionalProperties: false`), `Score` becomes `{ "type": "integer", "enum": [1,2,3,5,8,13] }`, enums become string enums in camelCase and
  a `[Flags]` enum becomes a unique array of camelCase names. They are cached in the static `LlmOutputSchemas` catalogue
  (`For<T>()`, `ByName`). A seventh entry, `ConnectionProbeOutput { Ok }`, serves TestAiProvider so no caller hand-writes a schema.
- **Strict options.** `LlmJson.Options` is the only parser configuration: camelCase, enums as strings (integers refused), `Score` as a plain integer
  validated by `Score.Create`, unmapped members disallowed, required constructor parameters and nullable annotations enforced, no trailing
  commas, comments, duplicate properties or numbers in strings. Flags enums are an array of names, not a number or a comma string: the clearest
  shape for a model, and the one that cannot encode an undefined combination.
- **Validator.** `LlmSchemaValidator` implements the subset the exporter produces (`type` as a name or array, `properties`, `required`, `enum`,
  `items`, nullable via `["x","null"]`, `additionalProperties: false`) and returns the first violation path. An undeclared property is reported on its parent path ("an
  undeclared property is not allowed."), never by its name: the name is model text (review 1, R1-09). It runs on the raw `JsonElement`
  BEFORE binding, so the path is exact and a mistake is a schema violation rather than a serializer message; binding then repeats the
  structural checks (a second guard) and runs the converters. `LlmOutputParser.Parse<T>` chains the three steps and never echoes the model
  text in its message. No new package is used.
- **Placement.** All of it lives in `Domain.Contracts/Agents/Llm/Schemas/` (System.Text.Json only). Infrastructure.Impl could not host it
  because the stages in Domain.Impl need the same schemas; Domain.Impl could not host it because the adapter could not reference it.
- **Golden files.** A unit test compares each schema to `docs/architecture/ai-schemas/<name>.schema.json` (2-space indent, LF). On mismatch the
  test fails and prints the regeneration command (`TASKPILOT_UPDATE_GOLDEN=1`), so any change of an output record is a reviewed diff. Another
  test fails on a golden file without a catalogue entry.
- **No repair.** The parser does not strip markdown fences or trim prose around the JSON; that is the retry's job (3.6).

## Consequences

- Adding or changing an output record means regenerating and reviewing a golden file in the same commit.
- A nullable property is not listed in `required` (the transform marks only non-nullable ones). None of the seven contracts has one; a record
  that adds one must give the parameter a default value, otherwise binding (required constructor parameters) and the schema disagree.
- Models that wrap their JSON in a code fence produce `Llm.InvalidOutput` and are retried; the evaluation of task 4.x may revisit that.
