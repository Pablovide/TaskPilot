# WS2 - Read API: projects and board (agent: Codex)

Branch `feat/walking-skeleton-ws2` from `feat/walking-skeleton`. First read `docs/orchestration/walking-skeleton/contract.md` fully
(autonomy, D1-D11, A1-A7, shared rules). You run fully non-interactive: never wait for approval or input.

## You OWN (exclusive)

- Domain: new `src/TaskPilot.Domain/Projects/Queries/**` and `src/TaskPilot.Domain/Tasks/Queries/**` (application services
  `ProjectQueries` / `BoardQueries` as `Result<T>`, read models, ports `IProjectReadStore` / `IBoardReadStore`), tests in
  `src/TaskPilot.Domain.Tests/**` (matching folders).
- Infrastructure: new `src/TaskPilot.Infrastructure/Queries/**` (EF Core, `AsNoTracking`, projection to read models, no N+1) and its
  registration extension `QueriesServiceCollectionExtensions` (one line added in `InfrastructureServiceCollectionExtensions`).
- Api: `Controllers/Projects/ProjectsController.cs` (only `ListProjects`; leave the other operations 501), `Controllers/Tasks/BoardController.cs`
  (`GetBoard`), `Contracts/Projects/**` and `Contracts/Tasks/**` (additive changes only, mirrored in `docs/api/**` + bundle, A1),
  mapping code under `src/TaskPilot.Api/Mapping/**`, OpenAPI verification.
- ADRs 0051-0053 (suggested: read-model/query-service split over loading aggregates; board projection ordering and column
  composition; project visibility rule). `docs/orchestration/walking-skeleton/ws2-report.md`.

## Work

1. `ListProjects` (`GET /api/v1/projects`): the projects visible to the current user (admin: all; member: via team membership or
   explicit project access, as the domain defines - read `Projects/Projects/ProjectAccess.cs`, `docs/domain/domain-model.md`
   and ADR 0035/0037), each with the user's role in the project and what the project card needs (name, key, description if the
   domain has it, member count, open/total task counts, last activity if derivable; omit anything the domain lacks and record a
   DECISION, D2). Follow cursor paging from `docs/api/conventions.md`.
2. `GetBoard` (`GET /api/v1/projects/{projectId}/board`): ADR 0041 board projection: five columns in order Backlog, ToDo, Doing,
   Review, Done (empty columns present), each with ordered `TaskCard` summaries (key, title, score, assignee kind Human/Agent +
   display name, status tag, blocked flag). Define "status tag" and ordering as the domain/ADR 0041 says; if `TaskCard` lacks a
   field the slice needs (project header: name/key; per-card assignee display name), extend the contract additively. 404 (ADR 0033)
   when the project does not exist or the caller has no access.
3. Access: the current user comes from WS1's `ICurrentUser` (Domain port, Api implementation over the JWT). WS1 is developed in
   parallel: until it merges, depend on a minimal `ICurrentUser { Guid UserId; Role Role }` port that you declare ONLY if WS1 has not
   committed it yet in `feat/walking-skeleton-ws1` (check `git log feat/walking-skeleton-ws1` in the main repo once, early); use the
   same name and shape so the lead can drop your duplicate at merge. Do not implement authentication yourself.
4. Controllers stay thin: validate route input, call the Domain service, map `Result` through WS1's `ResultExtensions` helper
   (`src/TaskPilot.Api/Http/ResultExtensions.cs`); if it does not exist when you start, write your mapping against the signature in
   `docs/api/conventions.md` section 2 and let the lead dedupe.
5. Tests: visibility matrix (admin, team member, project-access user, outsider), board column order and empty columns, task order,
   blocked flag, agent vs human assignee, counts. Domain-level with in-memory fakes of the ports (A7).
6. OpenAPI: confirm `/openapi/v1.json` still builds and lists both operations (a test or a documented `dotnet run` check).

## Acceptance

Shared-rule commands pass (0 warnings, format clean, all tests). Contract files and the bundle updated if and only if DTOs changed.
