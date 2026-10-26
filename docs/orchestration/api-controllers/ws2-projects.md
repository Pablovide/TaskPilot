# WS2: Projects controllers

Read first: `AGENTS.md`, `docs/orchestration/api-controllers/rules.md` (binding), the contract module(s) listed below
(`docs/api/modules/*.yaml`, plus `docs/api/components/common.yaml` and `docs/api/conventions.md`), and the existing files under
`src/TaskPilot.Api` (`Controllers/ApiControllerBase.cs`, `Contracts/Common`, `Program.cs`).

## Owns
- `src/TaskPilot.Api/Controllers/Projects/**`, `src/TaskPilot.Api/Contracts/Projects/**`

## Scope
All operations of `docs/api/modules/projects.yaml` (18): projects, archival, access grants, members, repository link, teams, team members. Repository credentials are write-only (R10).
