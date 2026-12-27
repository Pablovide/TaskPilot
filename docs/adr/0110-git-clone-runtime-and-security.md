# ADR 0110: Git clone runtime and security boundaries

- **Status:** Accepted (amended by [0164](0164-agents-deliver-to-git.md) and [0166](0166-push-safety-and-test-hosts.md): the Worker can push one commit to one
  working branch when the project allows it, so "must not write to a remote" and "no remote write operation" hold for the sync only)
- **Date:** 2026-11-30
- **Decision owners:** TaskPilot maintainers

## Context

Task 3.5b allows a project to link one repository and gives agents bounded read-only context from it. The API must not run Git,
the Worker must not write to a remote, and repository data is untrusted. The compose stack needs persistent clone storage while
keeping clones inaccessible to the API container.

## Decision

- Run repository synchronization in the Worker through LibGit2Sharp. Use a bare mirror-like clone under
  `<Git__ClonesRoot>/<projectId>/<linkId>` and fetch remote branches without checkout, hooks, submodule recursion, or LFS
  filters. The named `repos` volume is mounted only in the Worker. Compose sets `/var/lib/taskpilot/repos`; local development
  may use the system temporary directory.
- Permit HTTPS only, with exact case-insensitive host matching against the administrator-configured
  `Git__AllowedHosts` (default `github.com,gitlab.com,bitbucket.org`). Reject URL user-info, query, and fragment. Optional
  credentials are protected before persistence, never returned or logged, and sent by the Worker's own HTTPS subtransport in the
  `Authorization` header only when the host challenges (ADR 0108). No remote write operation is implemented.
- Resolve the host before each clone/fetch and reject any loopback, RFC 1918, CGNAT, link-local, IPv6 unique-local, multicast,
  unspecified, or Docker bridge address. Do not follow redirects to another host. The transport connects only to the validated addresses (pinned, ADR 0108), so DNS
  rebinding between check and connect is closed.
- Enforce `Git__SyncTimeoutSeconds` (default 300) and `Git__MaxRepositorySizeMB` (default 500). Oversized clones are removed.
  Repository text is read through the object database only; no repository file or hook is executed. The context provider applies
  the exclusions, delimiters, deterministic ranking, and token budget defined by contract G7. This read-only boundary limits
  the impact of prompt-injection text: it cannot cause a checkout, process execution, or remote write.
- Git sync messages use the shared `repository-sync` queue with the AMQP type selecting `SyncRepository` or
  `DeleteRepositoryClone`; the queue has its own DLQ. Publishing follows commit, and a single Worker instance serializes
  deliveries with prefetch 1 (ADR 0104).
- The runtime image is Ubuntu 24.04 via `mcr.microsoft.com/dotnet/aspnet:10.0`. The bundled `libgit2` native library and its
  shared-library dependencies were verified by hand in a one-off container (WS4); at runtime the Worker logs the loaded library
  once at startup (ADR 0107). The image build has no automated check.

## Consequences

The API has no clone-volume mount and cannot access Git data directly. A deployment with multiple Worker instances does not
have a distributed per-link lock; it must use one repository-sync consumer until coordination is introduced. Operators can
extend the hostname allow-list but cannot permit private or local addresses through that setting. The Worker's own HTTPS subtransport pins the
connection to the checked addresses (ADR 0108), so a DNS change between validation and connection cannot redirect it; redirects
to another host are separately refused.

Amended by the lead after review 1 (R1-07): the first version of this ADR described libgit2's own transport (credentials callback,
no pinning, a residual rebinding risk) and an image build check; WS2 replaced the transport (ADR 0108) and no build check exists.

## Alternatives considered

- **SSH or git protocol:** rejected because credentials and host validation are harder to constrain; HTTPS is the supported
  transport.
- **Mount clone storage into the API or run Git in the API:** rejected to keep network Git operations and untrusted repository
  parsing in the Worker.
- **Allow private/self-hosted addresses when explicitly configured:** rejected because this enables access to local services
  and private infrastructure.
- **Execute the `git` command line:** rejected; use the native library APIs and never execute repository-controlled content.
