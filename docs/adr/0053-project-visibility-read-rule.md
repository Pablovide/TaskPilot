# ADR 0053 - Project read visibility follows access grants

- Status: Proposed
- Date: 2026-10-27

## Context

Project access is granted to teams. The API must not reveal projects inaccessible to the caller, including through the board route.

## Decision

Administrators can read every project; other users can read projects when they belong to at least one team granted access. A missing and inaccessible project both return Common.NotFound.

## Options considered

- Treat project creation or project existence as access: rejected because the domain defines access through grants.
- Return 403 for an inaccessible project: rejected by ADR 0033.

## Consequences

Both project list and board filters must use this rule. Explicit user-level project access is not represented by the current domain model.
