# API contracts orchestration status (task 2.5)

Lead: Claude Code on `feat/api-contracts`. Resume with `/orchestration <phase>`.

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build TaskPilot.slnx -c Release` 0 warnings; `dotnet test` 854 passed (from `src/`) |
| Orca CLI | 1.4.229, runtime reachable |
| Redocly | `npx @redocly/cli@latest lint` works (not added to any package.json) |
| Base | `feat/api-contracts` created from `main` @ ac315e8 (architecture PR #4 already merged into main) |

## Deviations from the prompt

- Module files are standalone OpenAPI documents linted directly (`lint docs/api/modules/<file>.yaml`), because a root `paths` map cannot
  `$ref` a whole module file; the lead wires path items into the root at integration.
- `docs/api/openapi.yaml` carries a `/auth/refresh` PLACEHOLDER so `refreshCookie` is used (`no-unused-components`); removed with WS1.

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, status, redocly.yaml, root, common.yaml, stubs, 4 briefs + decisions.md) | done |
| 2 | Dispatch WS1-WS4 | pending |
| 3 | Integrate WS1, WS2, WS3, WS4 | pending |
| 4 | Lead changes (bundle, coverage.md, README, ADR index) | pending |
| 5 | Cross-review | pending |
| 6 | Verification | pending |
