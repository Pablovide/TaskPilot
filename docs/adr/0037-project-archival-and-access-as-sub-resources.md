# ADR 0037 - Archival and access grants are sub-resources of the project

- Status: Accepted
- Date: 2026-10-22

## Context

R5 prefers commands over generic CRUD. The Project aggregate has no edit method (name, key and description are immutable after creation) and its state changes are archive/unarchive and access grant/revoke.

## Decision

No `PATCH /projects/{id}` is exposed. Archival is the `archival` sub-resource (`POST` archives, `DELETE` unarchives, both returning the project). Access grants are the `access` collection: `POST` grants, `DELETE /access/{teamId}` revokes. The project key is never editable (stored task keys such as `TP-42` would drift).

## Options considered

- `PATCH /projects/{id}` with `archived`: rejected because it hides two domain commands behind a field.
- `PUT /access/{teamId}` for grants: rejected because the domain returns 409 on a duplicate, which a `PUT` should not.

## Consequences

Renaming a project or editing its description needs a new domain method first; listed as a request in the WS2 report.

## Addendum (review 1, finding 1): project members lookup

Team members are exposed as ids only and `ListUsers` is administrator-only, so a Member could not resolve any `Actor.userId` to a name or build the assignee picker of `AssignTask`. `GET /projects/{projectId}/members` (`ListProjectMembers`, `x-authz: ProjectAccess`, Must, cursor paginated) returns the users reachable through the teams granted access, as `{ id, displayName, isActive }` and never the email. It is a read-only projection over `Project.Access` and `Team.Members`; it adds no domain command and no new ADR number.
