# WS1: Identity + admin controllers

Read first: `AGENTS.md`, `docs/orchestration/api-controllers/rules.md` (binding), the contract module(s) listed below
(`docs/api/modules/*.yaml`, plus `docs/api/components/common.yaml` and `docs/api/conventions.md`), and the existing files under
`src/TaskPilot.Api` (`Controllers/ApiControllerBase.cs`, `Contracts/Common`, `Program.cs`).

## Owns
- `src/TaskPilot.Api/Controllers/Identity/**`, `src/TaskPilot.Api/Contracts/Identity/**`
- `src/TaskPilot.Api/Controllers/Admin/**`, `src/TaskPilot.Api/Contracts/Admin/**`

## Scope
All operations of `docs/api/modules/identity.yaml` (5) and `docs/api/modules/admin.yaml` (9). Auth endpoints use the refresh cookie and the `X-Requested-With` header (contract): model the header as `[FromHeader(Name = "X-Requested-With")]` where the contract lists it; the cookie is read in logic later, so do not model it. Secrets are write-only: request types carry them, response types never do (R10).
