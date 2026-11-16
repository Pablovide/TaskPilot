# API controllers orchestration status

Lead: Claude Code on `feat/api-controllers` (from `feat/api-contracts` @ 3df6862). Resume with `/orchestration <phase>`.

## Environment

| Item | State |
|---|---|
| Baseline | build 0 warnings, 854 tests passed (from `src/`) |
| New dependency | `Swashbuckle.AspNetCore.SwaggerUI` 10.3.1 (UI only; the document comes from the built-in `Microsoft.AspNetCore.OpenApi`), added to central package management on the user's explicit request for a Swagger endpoint |
| Swagger | `/swagger` UI over `/openapi/v1.json`, Development or `OpenApi:Expose=true` |
| Agents | Claude Code only (Codex terminals cannot start processes on this machine) |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (branch, package, shared API infrastructure, Swagger, briefs) | done |
| 2 | Dispatch WS1-WS4 (run_c74ff17aeb07) | done |
| 3 | Integrate WS1..WS4, resolve AgentRun reference in tasks | done: four clean merges; `AssignTask` 202 now typed `AgentRunResponse`; unused `UploadAttachmentRequest` removed |
| 4 | Contract parity check (runtime OpenAPI vs contract), build, tests, run app + Swagger | done |

## Dispatch (run_c74ff17aeb07)

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 1 identity + admin | Claude Code | task_99a2b8bd6583 | ctx_c7da7af361d3 | `feat-api-controllers-ws1` |
| 2 projects | Claude Code | task_f87ba042c72e | ctx_d1ffa5689bfd | `feat-api-controllers-ws2` |
| 3 tasks | Claude Code | task_c5c9bbe672d6 | ctx_8eb18e9ac899 | `feat-api-controllers-ws3` |
| 4 agents | Claude Code | task_3d56c95d19ef | ctx_cb0f2279902c | `feat-api-controllers-ws4` |

Orca restarted itself for an update while the workers ran; the four agents resumed automatically and finished. No work was lost.

## Verification

- Build 0 warnings, 0 errors; 854 tests passed; `dotnet format --verify-no-changes` clean.
- App started in Development (dummy connection string, no database reached): `/health` 200, `/openapi/v1.json` 200, `/swagger/index.html` 200.
  A sample call (`POST /api/v1/auth/login` with `{}`) reaches model binding and answers 400.
- Parity script (runtime document vs `docs/api/dist/openapi.bundled.yaml`): 64 contract operations, 64 runtime operations, no missing or
  extra operationId; method, path under `/api/v1`, response status codes (plus 501), header/query/path parameters (name, location,
  required) and request-body presence are equal for all 64. Header parameters (`If-Match`, `X-Requested-With`) are marked required by an
  operation transformer in `Program.cs`. Schema-level equality (property names, nullability, formats) was not machine-checked.

## Known gaps (out of scope: no logic)

- Every action answers 501 (`Common.NotImplemented` problem). No authentication or authorization is wired, `x-authz` is documentation only.
- Fixed in task 3.1 (`docs/orchestration/kanban-backend/`): framework model-binding errors now use the contract validation problem
  (`ValidationProblemFactory`) and a missing `If-Match` answers 428 (`IfMatchHeader`).
- Schema names differ from the contract where a Dto suffix was needed (`TaskDto`, `ProjectDto`, ...); `*Page` schemas are generic
  `CursorPage<T>`. Scores are `int` with `[Range(1, 13)]`, not the exact set {1,2,3,5,8,13}.
- The attachment size limit (10 MiB, 413) is not enforced yet.
