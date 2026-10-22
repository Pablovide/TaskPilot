# WS2: Projects

Read first: `AGENTS.md`, `docs/orchestration/api-contracts/decisions.md` (R1-R14 and shared rules, binding),
`docs/api/components/common.yaml`, `docs/architecture/README.md` and what it indexes, `docs/adr/README.md`,
`docs/domain/domain-model.md`, `docs/domain/rule-coverage.md`, `docs/db/schema.md`, and the C# domain in `src/TaskPilot.Domain`.
Design task: no controllers, DTOs or C# changes.

## Owns
- docs/api/modules/projects.yaml (projects, teams, team membership, project access, repository link, project settings)

## Flows
- docs/api/flows/repository-link.md

## ADR range
0035-0037 (only for decisions you actually take).

## Scope
Project, Team and ProjectAccess aggregates, repository link (read-only git access, ADR 0009; credentials write-only per R10, `hasCredentials` on reads), project settings (as the Project aggregate exposes). Board and tasks belong to WS3; do not define them. Members and administrators can both configure a project's repository (R4).

## Acceptance
- `npx @redocly/cli@latest lint` on each owned module file: 0 errors, 0 warnings.
- Every public domain command in your area is either an operationId or listed under "Domain commands NOT exposed and why".
- Report committed at `docs/orchestration/api-contracts/ws2-report.md`; commit all owned files on your branch.
