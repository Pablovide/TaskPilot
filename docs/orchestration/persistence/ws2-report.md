# WS2 report - Identity and Projects persistence

## Summary

EF mappings for the 7 Identity/Projects tables and the three repositories (`UserRepository`, `TeamRepository`,
`ProjectRepository`) are done and registered. The generated DDL matches `docs/db/schema.md` for these tables and every
repository query translates with `ToQueryString()`.

## Files

- `Persistence/Configurations/Identity/{User,RefreshToken,Team,TeamMember}Configuration.cs`: mapping of `identity` tables.
- `Persistence/Configurations/Projects/{Project,ProjectAccess,RepositoryLink}Configuration.cs`: mapping of `projects` tables.
- `Persistence/Repositories/Identity/{User,Team}Repository.cs`, `IdentityRepositoryRegistration.cs`: repositories + scoped registration.
- `Persistence/Repositories/Projects/ProjectRepository.cs`, `ProjectsRepositoryRegistration.cs`: repository + scoped registration.
- `Domain/Identity/Users/IUserRepository.cs`, `Identity/Teams/ITeamRepository.cs`, `Projects/Projects/IProjectRepository.cs`: new port methods (below).
- `docs/orchestration/persistence/ws2-report.md`: this report.

## Tables / queries implemented

Tables: `identity.Users`, `RefreshTokens`, `Teams`, `TeamMembers`; `projects.Projects`, `ProjectAccess`, `RepositoryLinks`.

Queries: GetById (User with RefreshTokens, Team with Members, Project with Accesses + RepositoryLink, split query), Add,
Update, Remove (Team only), GetByEmail, ExistsByEmail, CountActiveAdmins, GetByRefreshTokenHash, GetByTeam,
ExistsByName, GetTeamIdsForUser, GetByUser, ExistsByKey, GetAccessibleToTeams, GetAccessibleToUser (EXISTS chain
Projects -> ProjectAccess -> Teams -> TeamMembers, so no duplicates).

## Verification

Run from `src/`:
- `dotnet build TaskPilot.slnx -c Release`: 0 warnings, 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes`: clean.
- `dotnet test TaskPilot.slnx -c Release`: 790 passed, 0 failed.
- Scratch console project (temp dir, not committed) using `TaskPilotDbContext` directly (my tables only reference each other): model validates; DDL
  checked against schema.md: types/lengths, PKs (`TeamMembers (TeamId, UserId)`, `ProjectAccess (ProjectId, TeamId)`),
  unique indexes on `Users.Email`, `Teams.Name`, `Projects.Key`, `RepositoryLinks.ProjectId`, FKs (cascade from roots, NO ACTION
  for `TeamMembers.UserId`, `ProjectAccess.TeamId`/`GrantedBy`, no FK on `ReplacedBy`), `CK_Users_Role`,
  `CK_Projects_NextTaskNumber`, IX on `RefreshTokens.UserId/TokenHash`, `TeamMembers.UserId`, `ProjectAccess.TeamId/GrantedBy`.
  All 10 repository queries produced SQL via `ToQueryString()`. An Add + SaveChanges of a `User` produced a single `Email`
  column modification with the right value (the shared-column shadow property below does not conflict).

## Domain changes (ports only)

- `IUserRepository.UpdateAsync(User)`: brief CRUD; `GetByTeamAsync(TeamId)`: users of a team.
- `ITeamRepository.UpdateAsync(Team)`, `RemoveAsync(Team)`: brief CRUD; `GetByUserAsync(UserId)`: teams of a user.
- `IProjectRepository.UpdateAsync(Project)`: brief CRUD; `GetAccessibleToUserAsync(UserId)`: projects visible to a user.

## DECISION items

1. EF 10.0.13 cannot index a complex-type property (`HasIndex(x => x.Email.Value)`, the string path `"Email.Value"` and
   `Metadata.AddIndex` all throw). Unique indexes on `Users.Email`, `Teams.Name`, `Projects.Key` use a required shadow string
   property (`EmailKey`, `NameKey`, `KeyKey`) mapped to the same column as the complex property (same trick as `HasActor`).
   Side effect: those columns appear twice in generated SELECT lists. Index names are `IX_Users_Email`, `IX_Teams_Name`, `IX_Projects_Key`
   (not `UQ_`).
2. `TeamMember` and `ProjectAccess` use composite keys with the entity `Id` mapped to `UserId` / `TeamId` (schema.md decision 1).
3. `RefreshToken.ReplacedBy` is a plain column without FK (schema.md decision 4).
4. Name/key uniqueness is case-insensitive (default SQL Server collation); commented in repositories.
5. `TeamRepository.RemoveAsync` is implemented although the domain defines no team deletion; members cascade, a team referenced
   by `ProjectAccess` fails on the NO ACTION FK at save time.
6. `UpdateAsync` only calls `Update` for an untracked (detached) aggregate; tracked aggregates are persisted by change
   detection. Caveat: `Update` on a detached graph with client-assigned keys marks new children Modified, so callers should
   load the aggregate through the repository (the intended flow).
7. `GetByEmailAsync` also loads `RefreshTokens` so the returned aggregate is whole.
8. `GetAccessibleToTeamsAsync` / `GetAccessibleToUserAsync` are no-tracking, ordered by name, include Accesses + RepositoryLink. `GetByTeamAsync` is no-tracking ordered by display name.
9. `ProjectKey` is stored upper-case; no extra constraint added.

## Requests for changes outside owned files

None.
