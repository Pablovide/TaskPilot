# Controllers task: shared rules

Goal: expose the whole REST contract (`docs/api/openapi.yaml`, modules in `docs/api/modules/`, bundle in
`docs/api/dist/openapi.bundled.yaml`) as ASP.NET Core controllers and request/response classes in `src/TaskPilot.Api`, with NO logic.
Every action returns `NotImplementedYet()` (501 problem). No handlers, no domain calls, no EF, no validation logic beyond
declarative attributes. The runtime OpenAPI document (`/openapi/v1.json`) must become equivalent to the contract (R14): same paths
(under `/api/v1`), methods and operationIds, equivalent parameters, request bodies and response status codes and schemas.

## Already in place (lead, do not edit)

- `Controllers/ApiRoutes.cs` (`ApiRoutes.Prefix = "api/v1"`), `Controllers/ApiControllerBase.cs` (`[ApiController]`,
  `[Route(ApiRoutes.Prefix)]`, `NotImplementedYet()`).
- `Contracts/Common`: `ApiProblem`, `ValidationApiProblem`, `[ProblemResponse(status)]`, `[ValidationProblemResponse]`,
  `ProblemContentType.Value`, `ActorDto`, `TokenUsageDto`, `CursorPage<T>`.
- `Program.cs`: string enums (`JsonStringEnumConverter`), camelCase JSON, `MapOpenApi()` + Swagger UI at `/swagger` (Development).
  Do not edit `Program.cs`, `*.csproj`, `Directory.Packages.props` or lock files; request what you need in the report.

## Layout and naming

- Controllers: `src/TaskPilot.Api/Controllers/<Module>/<Name>Controller.cs`, namespace `TaskPilot.Api.Controllers.<Module>`, derive from
  `ApiControllerBase`. Group by resource (e.g. `TasksController`, `CommentsController`), one file per controller.
- Contracts: `src/TaskPilot.Api/Contracts/<Module>/*.cs`, namespace `TaskPilot.Api.Contracts.<Module>`. One public type per file.
  `<Module>` is `Identity`, `Admin`, `Projects`, `Tasks` or `Agents`.
- Class-level `[Route]` is NOT used on derived controllers (the base route already is `api/v1`); put the relative contract path on the
  action: `[HttpPost("tasks/{taskId:guid}/moves", Name = "MoveTask")]`. `Name` = the contract `operationId` EXACTLY (this is what the
  built-in OpenAPI generator emits as operationId). Route parameter names equal the contract parameter names (`taskId`, `projectId`).
- Types: contract schemas become C# `sealed record`s (immutable, positional or with `init` properties) named after the contract schema
  name. If the name clashes with a Domain type, a BCL type or an ASP.NET type (for example `Actor`, `Role`, `Score`, `TokenUsage`, `Task`,
  `ProblemDetails`), append `Dto`. Request bodies: `<OperationId>Request` unless the contract schema has a name. Ids are `Guid`;
  timestamps `DateTimeOffset`; enums are the Domain enums when one exists (`TaskStatus`, `ActorKind`, `Role`, `AgentRunStatus`,
  `EscalationKind`, ...) else a new enum in your Contracts namespace with EXACTLY the contract members. Free-form objects: a typed record,
  never `object`/`JsonElement` unless the contract says so.
- Nullability mirrors the contract: contract `required` => non-nullable property (and `required` keyword or positional); optional =>
  nullable. Use `System.ComponentModel.DataAnnotations` ONLY declaratively where the contract states it (`[StringLength]`, `[Range]`,
  `[RegularExpression]`); no custom validation code. Read-only/write-only: not modelled beyond the property being on request or response
  type only.
- Shared contract components already in `common.yaml` map to `Contracts/Common` (Actor, TokenUsage, CursorPage, Problem). Do not
  redefine them; if you need another shared type, define it in your module namespace and list it under "Requests for the lead".
- Query/header/route parameters: `[FromQuery]`, `[FromHeader(Name = "If-Match")]`, `Limit`/`Cursor` as `int limit = 50` and
  `string? cursor` with `[Range(1, 200)]` on limit. Response headers (ETag, Location, Retry-After, Content-Disposition): document with
  `[ProducesResponseType]` only; headers themselves cannot be expressed declaratively, so list them in the XML summary of the action.
- Content types: `[Consumes("application/merge-patch+json")]` for the PATCH, `[Consumes("multipart/form-data")]` + `IFormFile` for the
  attachment upload, `[Produces("application/json")]` default, file download returns `[Produces("application/octet-stream")]`
  (or the contract media type) with `FileResult`-less signature `IActionResult`.
- Responses: declare EVERY status code the contract lists for the operation: success with `[ProducesResponseType<T>(StatusCodes.StatusXXX)]`
  (use `ActionResult<T>` / `IActionResult`), 400 with `[ValidationProblemResponse]`, other errors with `[ProblemResponse(StatusCodes....)]`.
  Add the 501 (`[ProblemResponse(StatusCodes.Status501NotImplemented)]`) on every action. 204/202 without body use the plain overload.
- Every action carries `x-moscow`, `x-domain-command`, `x-authz` info as an XML doc `<remarks>` line `moscow: must; command: ...; authz: ...`
  copied from the contract (documentation only; no authorization attributes are added in this task, there is no auth yet).
- XML `<summary>` on each action = the contract `summary`. No other comments. No logic: body is exactly `return NotImplementedYet();`.
- Code style: file-scoped namespaces, primary constructors/records, nullable enabled, no unused usings, no warnings
  (`TreatWarningsAsErrors` is on). Match `Directory.Build.props`.

## Acceptance (each workstream)

- `cd src && dotnet build TaskPilot.slnx -c Release` reports 0 warnings, 0 errors; `dotnet test` stays at 854 passed.
- Every operation of your module in `docs/api/modules/<module>.yaml` has exactly one action with the same operationId, HTTP method and
  path; no extra routes. Produce a checklist table in your report (operationId -> controller.action) and state the count.
- Do not edit files outside your owned folders. Commit on your branch with the `caveman-commit` skill style, no agent attribution, no
  Co-Authored-By, never push.
- Report `docs/orchestration/api-controllers/ws<N>-report.md` (committed): Summary - Files - Operations (operationId, method, path,
  controller.action) - Deviations from the contract and why - Requests for the lead.
