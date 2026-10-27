# WS6c report - final e2e verification

Branch `Pablovide/feat-walking-skeleton-ws6c`, tree at the final state after cross-review fixes. Nothing pushed. No product code changed.

## Summary

All build, test and e2e checks pass. One contract deviation found: the board 404 is served as `application/json`, not `application/problem+json` (see below).

## Results

| Check | Result |
|---|---|
| `dotnet build` (src/TaskPilot.slnx) | pass, 0 warnings, 0 errors |
| `dotnet format --verify-no-changes` | pass |
| `dotnet test` | pass: Api.Tests 36/36, Domain.Tests 879/879 |
| `npm ci`, `npm run lint`, `npm run typecheck`, `npm run build` (web) | pass |
| `npx playwright test` against real stack, no patches (ws6b-report steps) | 4 passed |
| `GET /openapi/v1.json` (Development) | 200; lists `ListProjects` and `GetBoard` |
| `GET /api/v1/projects/{random guid}/board` with valid admin token | 404, **content-type `application/json`** (expected `application/problem+json`) |
| Screenshots login/projects/board | regenerated, 1440x900; login/projects identical, `board.png` differs by 28 bytes (92158 -> 92186), committed |
| Compose / Docker / CI | NOT RUN |

## Failing check: problem+json content type

Request: `GET http://localhost:8080/api/v1/projects/8374dd2f-793d-491a-a763-0b3283042601/board` with `Authorization: Bearer <admin token>`.

Response:

```
HTTP/1.1 404 Not Found
Content-Type: application/json; charset=utf-8

{"type":"about:blank","title":"The project does not exist or is not accessible.","status":404,"code":"Projects.NotFound","traceId":"00-..."}
```

Status and body are right; only the media type is off. Depends on `Accept`:

- `Accept: */*`, `Accept: application/json`, or no Accept: `application/json; charset=utf-8`.
- `Accept: application/problem+json`: `application/problem+json; charset=utf-8`.

`ResultExtensions.ToProblem` (src/TaskPilot.Api/Http/ResultExtensions.cs:55) sets `ContentTypes = { application/problem+json }` on the `ObjectResult`, but MVC content negotiation still picks `application/json` when the client does not ask for problem+json. For comparison, the missing-token 401 on `/api/v1/projects` is `application/problem+json`, while the bad-credentials 401 on `/auth/login` is `application/json`. Likely fix (not applied): write the problem with an explicit `Content-Type` (e.g. `ContentResult`/`JsonResult` with the media type, or register `application/problem+json` as a supported media type on the JSON output formatter) so it does not depend on Accept.

## Notes

- Also did `GET /api/v1/projects` with token: 200.
- Cleanup: Api and `next start` stopped (ports 8080/3000 free), `TaskPilotE2E` dropped, LocalDB instance stopped.
