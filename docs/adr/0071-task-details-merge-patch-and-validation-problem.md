# ADR 0071 - Task details editing as merge patch and one validation problem factory

- Status: Accepted
- Date: 2026-11-16

## Context

`UpdateTask` only reordered a card because the domain had no command to edit `title` or `description`. The Api also let framework model-binding errors escape as the default ASP.NET 400, without the `code` / `errors` / `traceId` shape every other error has, and a missing required `If-Match` header hit that same default 400 instead of 428.

## Decision

- New `TaskItem.EditDetails(string? title, string? description, DateTimeOffset now)`: refused in Done (`Tasks.TaskClosed`), title required and trimmed (`Tasks.TitleRequired`), at most 200 characters (`Tasks.TitleTooLong`), description trimmed, `null` becomes empty, at most 20000 characters (`Tasks.DescriptionTooLong`; the column is `nvarchar(max)`, the cap keeps one write bounded). It raises no event: domain-model.md plans none and the activity timeline is task 3.4. Comment bodies are capped at 10000 characters in the request DTOs.
- `UpdateTask` is a JSON merge patch (RFC 7396) over `title`, `description`, `position`: absent is unchanged, `title: null` is 400, `description: null` clears it, an empty patch is 400. `UpdateTaskRequest` tracks presence in the `init` accessors (flags marked `[JsonIgnore]`), so the OpenAPI schema keeps plain nullable properties and no custom converter is needed.
- A `double` position that is NaN, Infinity or outside the `decimal` range is 400 `Validation.Failed` with `errors.position`.
- One `InvalidModelStateResponseFactory` (`ValidationProblemFactory`) returns the contract problem (`Validation.Failed`, `errors` with camelCase field names, `traceId`, `application/problem+json`). Framework exception text is not echoed.
- The `If-Match` header is bound as nullable and validated by `IfMatchHeader` (428 when missing); the OpenAPI transformer still publishes it as required.

## Options considered

- A custom `JsonConverter` for presence: rejected, a converter makes the OpenAPI generator emit an empty schema.
- `JsonElement` or `Optional<T>` properties: rejected, they leak into the schema and the DTOs.
- Treat `title: null` as unchanged: rejected, RFC 7396 means null removes a member and a task cannot lack a title.

## Consequences

Clients can rename a task and reorder in the same request; both are applied in one unit of work or not at all. All 400s share one shape.
