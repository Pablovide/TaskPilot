# ADR 0035 - Project creation, archival and team administration are Administrator-only at the API

- Status: Proposed
- Date: 2026-10-22

## Context

`Project.Create`, `Project.Archive`/`Unarchive`, `Team.Create`, `Team.AddMember` and `Team.RemoveMember` take no role (P-04, decisions in the Project and Team aggregates leave it to the application). Granting project access is Administrator-only (P-06), and a project the caller cannot access returns 404 (R4).

## Decision

The API restricts all of them to `Role.Admin` (`x-authz: Administrator`). Every rejection of a non-administrator uses the single API-layer code `Auth.AdminRequired` (403), returned by the authorization gate before the domain is called; the domain checks (`Projects.NotAdmin`, `Identity.CreatorNotAdmin`, `Agents.NotAdmin`) stay as defence in depth and are unreachable through the API.

## Options considered

- Any authenticated user creates projects: rejected because the creator gets no access without an administrator grant and would not see the project they created.
- Auto-grant access to the creator's team: rejected because the domain has no notion of a "creator's team".
- Project members can archive: deferred; can be relaxed later without breaking clients.

## Consequences

Non-administrators cannot bootstrap projects or teams. Relaxing the rule later is backwards compatible. Needs confirmation by Pablo because P-04 states creation is not Admin-only in the domain.
