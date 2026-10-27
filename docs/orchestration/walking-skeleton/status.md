# Walking skeleton orchestration status (task 2.7)

Lead: Claude Code on `feat/walking-skeleton`. Resume with `/orchestration <phase>`. Pablo is not available: no question is asked,
every open point is a DECISION line below.

## Environment

| Item | State |
|---|---|
| Baseline | `dotnet build -c Release` 0 warnings; `dotnet test -c Release` 854 passed; format clean; web `lint` / `typecheck` / `build` pass |
| Orca CLI | 1.4.241, runtime reachable |
| Docker | CLI 20.10.22, Compose v2.15.1 installed; daemon NOT running: all container steps NOT RUN (config validation only) |
| Toolchain | .NET SDK 10.0.301, Node v26.0.0 (web declares 24.x) |
| Base | `feat/walking-skeleton` from `main` @ 2c9d7d5 (`feat/architecture` is already an ancestor of main) |
| Figma | MCP reachable; six reference PNGs exported to `docs/design/figma/` |

## Phases

| # | Phase | State |
|---|---|---|
| 1 | Ground (baseline, branch, packages, Figma PNGs, status, 6 briefs + contract) | done |
| 2 | Dispatch WS1, WS2, WS3, WS5 in parallel; WS4 after WS3 merged; WS6 last | pending |
| 3 | Integrate WS1, WS2, WS3, WS5, WS4, WS6 | pending |
| 4 | Lead changes (migration if any, ADR + architecture README indexes, overview request flow) | pending |
| 5 | Cross-review | pending |
| 6 | Verification | pending |

## Dispatch

| WS | Agent | Task | Dispatch | Worktree |
|---|---|---|---|---|
| 1 | Claude Code | | | |
| 2 | Codex | | | |
| 3 | Claude Code | | | |
| 4 | Claude Code | | | |
| 5 | Codex | | | |
| 6 | Claude Code | | | |

## DECISION lines (lead)

- DECISION L1: base path is `/api/v1`, not `/api`. Why: the repo already holds an accepted contract (ADR 0030/0032/0034,
  `docs/api/openapi.yaml`) and 501 controller stubs under `/api/v1`; D3/D4 describe the same operations. Rejected: adding parallel
  `/api/...` routes (duplicates the contract, breaks contract-first).
- DECISION L2: no new refresh-token model and no migration expected. Why: `User.IssueRefreshToken`, `RefreshToken` entity and table
  `RefreshTokens` already exist (schema.md). Rejected: a second model per D3's conditional.
- DECISION L3: ADR ranges shifted to 0046-0065 (0030-0045 taken by api-contracts).
- DECISION L4: `docs/ui-design-system.md` is missing, so D7's "verbatim @theme" source does not exist. WS3 authors it from the Figma
  Foundations/Components pages and owns it; WS4/WS6 start after WS3 is merged. Rejected: lead writing it (it is WS3's design work).
- DECISION L5: D10 package versions aligned to the repo's 10.0.13 pin (Identity.Core, JwtBearer 10.0.13; 10.0.14 broke the central
  transitive pin on `Microsoft.Extensions.DependencyInjection.Abstractions`). RabbitMQ.Client 7.2.2, TanStack Query 5.105.0,
  Playwright 1.64.1. Added `"e2e": "playwright test"` script to `web/package.json`.
- DECISION L6: shared contract and amendments live in `contract.md`; each brief references it instead of repeating it (workers
  branch from this commit so the file is in their worktree).
- DECISION L7: Docker unavailable (daemon down). Starting Docker Desktop is out of scope for an unattended run; compose `up`, image
  builds, and the Playwright run against the stack are NOT RUN. WS6 still writes the specs and CI runs them.
