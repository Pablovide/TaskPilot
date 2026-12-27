# ADR 0106 - Repository API operations

- Status: Accepted (amended by [0159](0159-post-commit-messages-of-in-process-handlers.md): messages of in-process handlers are published by a decorator of the unit of work, after the commit)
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

## Amendment (3.5b review 1)

- **After the request (R1-02).** The commit that a message follows, the publish and the save that records a failed publish do
  not use the request token. Each has its own 10 s limit, so a client that disconnects cannot leave a stored state without its
  message. The commit is included because a cancellation that arrives while the database commits would do the same. This applies
  to Link, Update, Sync and Unlink. A publish that fails or times out is recorded as `Failed`; if that save fails too, the stale
  rule of ADR 0103 recovers the link.
- **Stale state (R1-02).** Sync queues again when the pending state is stale. The responses carry `syncStale`, computed by the
  server, so the settings page can enable "Sync now". Rejected: exposing the start time and computing it in the browser, which
  does not know the configured timeout and has its own clock.
- **Lost saves (R1-05).** Sync discards its changes, reloads and answers 202 with the stored state without publishing. Link,
  Update and Unlink answer 409 `Concurrency.Conflict`. When the save that records a failed publish loses, the response is the
  stored state.
- **Credential values (R1-04).** `credentials` is absent, null or a string; any other JSON kind is 400 `Validation.Failed`. A
  blank string means no token on Link and clear on Update. An omitted value keeps the token only on the same host and port
  (ADR 0103).
- **Limiter key (R1-06).** The project part is the parsed id in its `D` form, so another spelling (letter case, braces, no
  dashes) has no quota of its own. Values that are not an id share one bucket.
