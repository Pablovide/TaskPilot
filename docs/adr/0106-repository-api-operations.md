# ADR 0106 - Repository API operations

- Status: Accepted
- Date: 2026-11-30

## Context

The Api owns project repository links while the Worker owns Git access. The Api must validate configured hosts, protect credentials,
persist state before dispatch, and return bounded metadata without exposing ciphertext or tokens (3.5b G2-G9).

## Decision

- All six project repository actions load through `ProjectAccessGuard`; an inaccessible project is indistinguishable from a missing one.
- `Git:AllowedHosts` is parsed as trimmed comma-separated hosts and matched case-insensitively and exactly. A trailing-dot host is
  refused rather than normalized.
- Link credentials are optional and protected before entering the aggregate. On update, omitted credentials mean Keep; explicit null
  or empty credentials mean Clear; a non-empty string means Replace. Read responses expose only `hasCredentials`.
- Link, changed update, explicit sync and unlink save their project state before publishing integration messages. Sync requests for an
  already Queued or Syncing link are idempotent and return its current state without another message. Sync is limited to six requests
  per minute per project and caller (amended by the lead after WS6 finding F1: the limiter runs before authorization, so a
  partition by project alone let callers without access lock a project's members out; the idempotency rule still bounds the work
  per project).
- If sync dispatch throws after the commit, the service moves the link through Syncing to Failed with the fixed `NetworkError`
  message and saves it. This restores the ability to request sync after an otherwise stranded Queued state.
- Link is permitted for archived projects; explicit sync is refused with `Projects.Archived`.
- Branches are read from the last successful persisted snapshot, with the configured default branch first. A missing link is 404 and
  a link without a successful sync is 409.

## Options considered

- Strip trailing dots from hosts: rejected because the allow-list contract is exact and silent normalization changes the configured
  host identity.
- Retry publishing on a repeated sync request when state is Queued: rejected because it violates G4 idempotency; transition to a
  fixed failure state after a known dispatch exception instead.

## Consequences

- The allow-list is checked by both Api and Worker; DNS/address checks remain the Worker clone store's responsibility.
- Integration messages are never published from the unit of work.
- A caller cannot retrieve a credential after linking it.
