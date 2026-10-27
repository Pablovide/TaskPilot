# ADR 0048 - Authorization: fallback policy, AdminOnly and project membership

- Status: Proposed
- Date: 2026-10-27

## Context
Every operation declares `x-authz` (Anonymous, Authenticated, Administrator, ProjectAccess; ADR 0033). The Api needs one place that enforces it.

## Decision
The ASP.NET Core fallback authorization policy requires an authenticated user, so every endpoint is protected unless it opts out with `[AllowAnonymous]` (Login, RefreshSession, Logout, `/health`, the OpenAPI document). The named policy `AdminOnly` requires claim `role = Admin`. Failures are written as ProblemDetails by one authorization result handler: 401 `Auth.Unauthenticated` or `Auth.AccessTokenExpired`, 403 `Auth.AdminRequired`. Project access is not a policy: the Domain port `IProjectAccessService.CanAccessAsync(projectId)` (with `ICurrentUser { UserId, Role }`) is called by the application code of project and board endpoints, and a denial is the same 404 `Common.NotFound` as a missing project. An Admin reaches every existing project; a Member reaches a project when one of their teams has `ProjectAccess` on it (`Project.HasAccess`).

## Options considered
- A resource-based `IAuthorizationRequirement` for projects: rejected; the handlers would need the project loaded by the filter and cannot return the uniform 404 of ADR 0033.
- `[Authorize]` on every controller: rejected; a forgotten attribute would leave an endpoint open, the fallback policy fails closed.

## Consequences
New endpoints are authenticated by default. The implementation of `IProjectAccessService` joins Identity and Projects, so it lives in Infrastructure (the Domain convention tests forbid cross-module types). Admin visibility of all projects is a decision to confirm.
