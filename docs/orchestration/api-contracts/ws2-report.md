# WS2 report: Projects

## Summary
`docs/api/modules/projects.yaml` defines 17 operations for projects, teams, team membership, project access, the repository link and archival, with Problem Details errors, examples and `x-*` extensions. One flow (repository link) and three ADRs were written. Lint is clean.

## Files
- docs/api/modules/projects.yaml
- docs/api/flows/repository-link.md
- docs/adr/0035-admin-only-project-and-team-administration.md (Proposed)
- docs/adr/0036-write-only-repository-credentials-with-full-replacement.md
- docs/adr/0037-project-archival-and-access-as-sub-resources.md
- docs/orchestration/api-contracts/ws2-report.md

## Decisions implemented
- R1: kebab-case plural paths, PascalCase operationIds, `x-moscow`, `x-domain-command` on every operation.
- R2: all errors `application/problem+json` with the domain `code`.
- R4: `x-authz` on every operation; inaccessible project/team returns 404; members and admins both configure the repository.
- R5: archival and access as command sub-resources; no generic project PATCH.
- R9: projects and teams are not paginated (see DECISION).
- R10: `credentials` is `writeOnly`; reads expose `hasCredentials`.

## Operations
| operationId | method | path | x-moscow | x-domain-command |
|---|---|---|---|---|
| ListProjects | GET | /projects | must | query |
| CreateProject | POST | /projects | must | Project.Create |
| GetProject | GET | /projects/{projectId} | must | query |
| ArchiveProject | POST | /projects/{projectId}/archival | should | Project.Archive |
| UnarchiveProject | DELETE | /projects/{projectId}/archival | should | Project.Unarchive |
| ListProjectAccess | GET | /projects/{projectId}/access | must | query |
| GrantProjectAccess | POST | /projects/{projectId}/access | must | Project.GrantAccess |
| RevokeProjectAccess | DELETE | /projects/{projectId}/access/{teamId} | must | Project.RevokeAccess |
| GetProjectRepository | GET | /projects/{projectId}/repository | must | query |
| LinkProjectRepository | POST | /projects/{projectId}/repository | must | Project.LinkRepository |
| UpdateProjectRepository | PUT | /projects/{projectId}/repository | should | Project.UpdateRepositoryLink |
| UnlinkProjectRepository | DELETE | /projects/{projectId}/repository | should | Project.UnlinkRepository |
| ListTeams | GET | /teams | must | query |
| CreateTeam | POST | /teams | must | Team.Create |
| GetTeam | GET | /teams/{teamId} | must | query |
| AddTeamMember | POST | /teams/{teamId}/members | must | Team.AddMember |
| RemoveTeamMember | DELETE | /teams/{teamId}/members/{userId} | must | Team.RemoveMember |

## Domain commands NOT exposed and why
- `Project.RecordSync`: called by the worker, no actor.
- `Project.ReserveTaskNumber`: internal to task creation (tasks module).
- `Project.HasAccess`, `Team.HasMember`: queries used by authorization, not API operations.
- Project rename, description edit, key change, team rename and team delete: the domain has no such method (key is immutable by decision; teams cannot be renamed or deleted).

## Lint result
`npx @redocly/cli@latest lint docs/api/modules/projects.yaml`: valid, 0 errors, 0 warnings.

## DECISION items
- Projects and teams lists are not paginated (R9 does not list them).
- CreateProject, ArchiveProject, UnarchiveProject, CreateTeam, AddTeamMember, RemoveTeamMember are Administrator-only at the API (ADR 0035, Proposed; P-04 says the domain does not require it).
- `nextTaskNumber` not exposed.
- UpdateProjectRepository replaces the credential; omitting `credentials` removes it (ADR 0036).
- `credentials` plaintext max 1024 characters.
- 404 code `Common.NotFound` for missing aggregates (the domain has no such error).
- 403 code `Auth.Forbidden` for API-layer role checks; `Projects.NoAccess` is masked as 404 (R4).
- Team members expose `{ userId, joinedAt }` only.
- AddTeamMember with an unknown or inactive user returns 400 (`Validation.Failed` / `Identity.UserInactive`).
- Grant/revoke access use `Projects.NotAdmin` (403).

## Requests for changes outside owned files
- WS1: add `Common.NotFound` and `Auth.Forbidden` to the status mapping table; expose user lookup so clients can resolve team member `userId` to display names.
- Domain (src/): an option on `Project.UpdateRepositoryLink` to keep the existing credential; project edit method (name, description) if wanted; a role/actor on `Team.*` and `Project.Archive` if the domain should enforce authorization.
- Lead: index ADRs 0035-0037 in docs/adr/README.md; wire path items into openapi.yaml; add `projects` tags/`includeArchived` as needed. No SHARED-CANDIDATE components were needed.
