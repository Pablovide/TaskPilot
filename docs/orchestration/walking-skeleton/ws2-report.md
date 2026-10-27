# WS2 report: read API

## Summary

Implemented Domain query services and ports, no-tracking EF projections, DI registration, and thin `ListProjects` and `GetBoard` controllers. Project cards return visibility role, member/task counts, and last activity; boards return the project header, five ordered columns (including empty ones), ordered cards, assignee display names, status, blocked information, and the persisted rowversion. Updated the additive DTO contract and bundled OpenAPI document.

## Files

- Domain read models, query services/ports, `ICurrentUser`, and the not-found domain error.
- Infrastructure read stores and query DI registration.
- API project and board contracts/controllers.
- `docs/api/modules/{projects,tasks}.yaml` and `docs/api/dist/openapi.bundled.yaml`.
- ADRs 0051-0053 and `src/TaskPilot.Domain.Tests/Tasks/Queries/BoardQueriesTests.cs`.

## Decisions implemented (D/A)

- D4, A1, A2, A3, A5, A6, A7.
- ADR 0051: dedicated read projection/query port rather than aggregate loading for list cards.
- ADR 0052: fixed five-column composition in the Domain query and card order by position, then task number.
- ADR 0053: admin sees all projects; other users see projects accessible through a granted team; inaccessible and missing board projects produce 404.

## Tests added

- Board query returns five columns in fixed order, keeps empty columns, sorts cards, and maps inaccessible projects to not found.
- No Infrastructure/API test project exists, so the SQL visibility matrix and EF translation are not covered by automated tests in this workstream.

## Verification

- `dotnet build TaskPilot.slnx -c Release` — passed, 0 warnings, 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes` — passed.
- `dotnet test TaskPilot.slnx -c Release` — passed, 856 tests.
- `npx @redocly/cli@latest bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml` — passed.
- Static bundled-document inspection — passed; `ListProjects` and `GetBoard` are present with the updated schemas.
- Live `/openapi/v1.json` check — NOT RUN as instructed by coordinator; no runtime process check is included as evidence.
- `npm ci` — FAILED: install stalled and a retry failed with `ENOTEMPTY` while removing `web/node_modules/es-abstract/2016` (Node 26 is also outside the package's required Node 24.x engine). Consequently `npm run lint`, `npm run typecheck`, and `npm run build` could not run because `eslint`, `tsc`, and `next` were unavailable.

## DECISION items

- Projects are not cursor-paginated: the accepted project contract has no paging parameters and R9 names the paginated resources; adding project paging would change the existing contract beyond the requested fields.
- Project visibility is team-grant based because the domain has no individual project-access model. Project role is `Admin` for administrators and `Member` for other visible users.
- `status` is the domain `TaskStatus` tag; blocked state is a separate boolean/detail. Cards use the task aggregate's persisted shadow `Version` rowversion converted to the numeric contract field.
- Project last activity is the maximum activity occurrence timestamp across its tasks; `null` means no activity exists.

## Requests for changes outside owned files

- WS1 must register its API implementation of the shared `ICurrentUser` port and its shared `ResultExtensions` mapping before the endpoints can be exercised through authenticated requests. The Domain port is declared in this branch because the WS1 branch had no commit defining it when checked.
- Add an Infrastructure/API test project in a lead-owned change if automated EF translation and project visibility matrix tests are required (A7).
- The current domain represents project access only through granted teams; a separate individual project grant requires a domain-model change if desired.
