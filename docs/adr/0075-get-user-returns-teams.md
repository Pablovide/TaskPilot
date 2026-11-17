# ADR 0075 - GetUser returns the user's teams

- Status: Accepted
- Date: 2026-11-17
- Implements: task 3.2 U5 and U8

## Context

Task 3.2 fixes that GetUser returns the user's teams (U5), but the published `User` schema has no such field, and every user
response (CreateUser, ListUsers, ChangeUserRole, Deactivate, Reactivate) reuses `User`. U8 says a missing field is a contract change,
never a field invented in the runtime only.

## Decision

GetUser answers a new schema `UserDetail`: the fields of `User` plus `teams` (`UserTeam`: `id`, `name`), ordered by team name and
empty when the user is in no team. Every other user response keeps `User`. The read side adds `IUserReadStore.ListTeamsAsync` (teams
whose members include the user, typed-id comparison as 3.1 L16) and `UserQueries.GetAsync` returns `UserDetailReadModel`.

## Options considered

- Add `teams` to `User` everywhere: rejected, the command responses map from the `User` aggregate, which has no teams, and ListUsers
  would need one more query per page for a field the list screen can derive from ListTeams.
- Leave GetUser without teams (the WS1 proposal): rejected, it contradicts U5.

## Consequences

Additive for clients: GetUser gains one required field; other operations are unchanged. The JSON contract fixture of the authorization
parity test is regenerated with the bundle.
