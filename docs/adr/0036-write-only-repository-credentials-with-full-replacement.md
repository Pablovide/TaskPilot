# ADR 0036 - Repository link credentials are write-only and replaced on update

- Status: Superseded by 0103 (the full-replacement rule; credentials stay write-only)
- Date: 2026-10-22

## Context

R10 forbids returning secrets. `Project.UpdateRepositoryLink` overwrites the credential with the value passed in, including null.

## Decision

`credentials` is a `writeOnly` property on the link request; responses expose `hasCredentials`. `PUT /projects/{id}/repository` is a full replacement: omitting `credentials` removes the stored credential. Link and update are separate operations (`POST` and `PUT`) because the domain distinguishes `RepositoryAlreadyLinked` (409) from `RepositoryNotLinked` (404).

## Options considered

- Keep the existing credential when omitted: rejected because the domain cannot express it without a change in `src/`.
- Single upsert `PUT`: rejected because it hides the two distinct domain errors.

## Consequences

A client changing only the branch must resend the credential. A "keep credential" option in the domain would remove this and is listed as a request in the WS2 report.
