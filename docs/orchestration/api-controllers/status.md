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
| 2 | Dispatch WS1-WS4 | pending |
| 3 | Integrate WS1..WS4, resolve AgentRun reference in tasks | pending |
| 4 | Contract parity check (runtime OpenAPI vs contract), build, tests, run app + Swagger | pending |
