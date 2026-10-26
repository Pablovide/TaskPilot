# WS2 report: Projects controllers

## Summary

All 18 operations of `docs/api/modules/projects.yaml` are exposed as controller actions returning `NotImplementedYet()`.
`dotnet build TaskPilot.slnx -c Release`: 0 warnings, 0 errors. `dotnet test`: 854 passed.

## Files

- `src/TaskPilot.Api/Controllers/Projects/`: `ProjectsController`, `ProjectAccessController`, `ProjectMembersController`,
  `ProjectRepositoryController`, `TeamsController`, `TeamMembersController`.
- `src/TaskPilot.Api/Contracts/Projects/`: `ProjectDto`, `ProjectList`, `CreateProjectRequest`, `ProjectMember`, `ProjectAccessDto`,
  `ProjectAccessList`, `GrantProjectAccessRequest`, `RepositoryLinkDto`, `RepositoryLinkRequest`, `TeamMemberDto`, `TeamDto`,
  `TeamList`, `CreateTeamRequest`, `AddTeamMemberRequest`.

## Operations (18)

| operationId | method | path | controller.action |
|---|---|---|---|
| ListProjects | GET | /projects | ProjectsController.ListProjects |
| CreateProject | POST | /projects | ProjectsController.CreateProject |
| GetProject | GET | /projects/{projectId} | ProjectsController.GetProject |
| ArchiveProject | POST | /projects/{projectId}/archival | ProjectsController.ArchiveProject |
| UnarchiveProject | DELETE | /projects/{projectId}/archival | ProjectsController.UnarchiveProject |
| ListProjectAccess | GET | /projects/{projectId}/access | ProjectAccessController.ListProjectAccess |
| GrantProjectAccess | POST | /projects/{projectId}/access | ProjectAccessController.GrantProjectAccess |
| RevokeProjectAccess | DELETE | /projects/{projectId}/access/{teamId} | ProjectAccessController.RevokeProjectAccess |
| ListProjectMembers | GET | /projects/{projectId}/members | ProjectMembersController.ListProjectMembers |
| GetProjectRepository | GET | /projects/{projectId}/repository | ProjectRepositoryController.GetProjectRepository |
| LinkProjectRepository | POST | /projects/{projectId}/repository | ProjectRepositoryController.LinkProjectRepository |
| UpdateProjectRepository | PUT | /projects/{projectId}/repository | ProjectRepositoryController.UpdateProjectRepository |
| UnlinkProjectRepository | DELETE | /projects/{projectId}/repository | ProjectRepositoryController.UnlinkProjectRepository |
| ListTeams | GET | /teams | TeamsController.ListTeams |
| CreateTeam | POST | /teams | TeamsController.CreateTeam |
| GetTeam | GET | /teams/{teamId} | TeamsController.GetTeam |
| AddTeamMember | POST | /teams/{teamId}/members | TeamMembersController.AddTeamMember |
| RemoveTeamMember | DELETE | /teams/{teamId}/members/{userId} | TeamMembersController.RemoveTeamMember |

## Deviations from the contract and why

- `Project`, `ProjectAccess`, `RepositoryLink`, `Team`, `TeamMember` clash with Domain types, so they are `...Dto` (R-naming rule).
- `ProjectMemberPage` is `CursorPage<ProjectMember>` from `Contracts/Common` instead of a dedicated record; the runtime schema name
  will differ from the contract's `ProjectMemberPage` but the shape is the same.
- `RepositoryLinkRequest.Url` is `string` (not `Uri`) so `[StringLength(2048)]` works; `RepositoryLinkDto.Url` is `Uri`.
- Contract `minLength`/`maxLength`/`pattern` on response-only schemas are not modelled (response types carry no attributes).
- Response headers (`Location` on 201) are listed in the action XML summary only.
- Success types use `ActionResult<T>`; 204 actions use `IActionResult`.

## Requests for the lead

None.
