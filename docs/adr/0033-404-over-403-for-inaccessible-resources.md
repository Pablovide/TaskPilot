# ADR 0033 - 404 over 403 for inaccessible resources

- Status: Accepted
- Date: 2026-10-22

## Context
Access to projects is granted through teams (N:M ProjectAccess) plus a global Admin role. A 403 on a project the caller cannot see would confirm that the id exists. Decision R4.

## Decision
A project, or anything under it, that the caller cannot access returns 404 with the same body as a missing one. 403 is only for an authenticated user lacking a role on a resource it can see, for example a non-admin calling `/admin/*`. Each operation declares `x-authz: Anonymous | Authenticated | Administrator | ProjectAccess`.

## Options considered
- 403 for everything denied: rejected because it allows enumerating project and task ids.
- 404 everywhere including admin routes: rejected because the admin area is public knowledge and 403 helps legitimate users diagnose.

## Consequences
Authorization code must treat "not found" and "no access" identically, including timing-insensitive lookups through ProjectAccess. A 403 below a project is allowed only when the caller can already see the resource (it reached it through project access): for example `EditComment` returns 403 `Tasks.NotCommentAuthor` or `Tasks.AgentCommentImmutable` to a project member who sees the comment. Inaccessible projects, and anything below them, stay 404.
