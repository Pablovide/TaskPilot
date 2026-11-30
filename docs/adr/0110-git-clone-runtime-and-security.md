# ADR 0110: Git clone runtime and security boundaries

- **Status:** Accepted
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
  credentials are protected before persistence, never returned or logged, and supplied only through LibGit2Sharp's credential
  callback. No remote write operation is implemented.
- Resolve the host before each clone/fetch and reject any loopback, RFC 1918, CGNAT, link-local, IPv6 unique-local, multicast,
  unspecified, or Docker bridge address. Do not follow redirects to another host. The transport does not pin its connection to
  the validated address, leaving DNS rebinding as a residual risk.
- Enforce `Git__SyncTimeoutSeconds` (default 300) and `Git__MaxRepositorySizeMB` (default 500). Oversized clones are removed.
  Repository text is read through the object database only; no repository file or hook is executed. The context provider applies
  the exclusions, delimiters, deterministic ranking, and token budget defined by contract G7. This read-only boundary limits
  the impact of prompt-injection text: it cannot cause a checkout, process execution, or remote write.
- Git sync messages use the shared `repository-sync` queue with the AMQP type selecting `SyncRepository` or
  `DeleteRepositoryClone`; the queue has its own DLQ. Publishing follows commit, and a single Worker instance serializes
  deliveries with prefetch 1 (ADR 0104).
- The runtime image is Ubuntu 24.04 via `mcr.microsoft.com/dotnet/aspnet:10.0`. The image build verification confirms the
  bundled `libgit2` native library exists and has no unresolved shared-library dependencies.

## Consequences

The API has no clone-volume mount and cannot access Git data directly. A deployment with multiple Worker instances does not
have a distributed per-link lock; it must use one repository-sync consumer until coordination is introduced. Operators can
extend the hostname allow-list but cannot permit private or local addresses through that setting. Since libgit2 does not pin
the checked DNS address in this implementation, a DNS change between validation and connection remains a bounded SSRF residual
risk; redirects to another host are separately refused.

## Alternatives considered

- **SSH or git protocol:** rejected because credentials and host validation are harder to constrain; HTTPS is the supported
  transport.
- **Mount clone storage into the API or run Git in the API:** rejected to keep network Git operations and untrusted repository
  parsing in the Worker.
- **Allow private/self-hosted addresses when explicitly configured:** rejected because this enables access to local services
  and private infrastructure.
- **Execute the `git` command line:** rejected; use the native library APIs and never execute repository-controlled content.
