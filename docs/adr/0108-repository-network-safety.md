# ADR 0108 - Repository network safety: address filter, pinned transport, credentials

- Status: Accepted (amended by [0165](0165-push-from-the-shallow-clone.md): "nothing can push" holds for the fetch transport only, a push has
  its own; and by [0166](0166-push-safety-and-test-hosts.md): the push follows no redirect at all, and test hosts in Development skip the address filter)
- Date: 2026-11-30

## Context
The Worker connects to an address a user typed (G2) and may send a token to it (G3). The allow-list limits host names, not what
they resolve to. libgit2's https transport resolves the host itself, so a check made before it can be bypassed by a second DNS
answer, and LibGit2Sharp 0.32.0 does not expose libgit2's redirect option (`RemoteRedirectMode` exists, `FetchOptions` has no
member for it).

## Decision
- **Own transport.** A LibGit2Sharp `RpcSmartSubtransport` is registered for `https` and replaces libgit2's. It uses
  `SocketsHttpHandler` and implements upload-pack only; receive-pack throws, so nothing can push. Without a running fetch of the
  clone store it refuses to work.
- **Pinning.** `ConnectCallback` resolves the host (port `IHostAddressResolver`), refuses the connection if ANY address is
  blocked, and connects to the addresses it just checked. There is no second lookup, so no rebinding window. TLS verifies the
  certificate against the host name with the platform's default validation.
- **No proxy, cookies or automatic redirects.** Through a proxy the proxy would resolve the host and the filter would check
  nothing.
- **Redirects.** Followed only for the first request (the ref advertisement), at most 5 times, and only to https on the same host
  and port without user information. A redirect to anywhere else is "Host not allowed". Any other redirect is "Network error".
- **Blocked IPv4:** 0/8, 10/8, 100.64/10, 127/8, 169.254/16, 172.16/12, 192.0.0/24, 192.0.2/24, 192.88.99/24, 192.168/16,
  198.18/15, 198.51.100/24, 203.0.113/24, 224/4, 240/4. The Docker bridge pools (172.17.0.0/16 and the rest of 172.16/12,
  192.168/16 with Docker Desktop's 192.168.65/24) are inside these.
- **IPv6 fails closed:** only 2000::/3 is accepted (so `::`, `::1`, NAT64, 100::/64, fc00::/7, fe80::/10, fec0::/10 and ff00::/8
  are refused), minus 2001::/32, 2001:2::/48, 2001:10::/28, 2001:20::/28, 2001:db8::/32, 2002::/16 and 3fff::/20. An IPv4-mapped
  address is judged by the IPv4 rules.
- **Credentials.** The stored secret is unprotected only inside the credentials callback, which the transport triggers through
  `AcquireCredentials` after a 401. The token then lives in the Basic `Authorization` header of that fetch. It is never in a URL,
  the clone's config, a log, an exception or a process argument. A missing or undecryptable token is "Authentication failed".
- **User name per host:** `x-access-token` for github.com, `oauth2` for gitlab.com, `x-token-auth` for bitbucket.org, otherwise
  `x-access-token`. The contract has no user name field.
- **HTTP statuses:** 401 and 403 are "Authentication failed", 404 and 410 "Repository not found", anything else, including DNS,
  connection and TLS failures, "Network error".

## Options considered
- Checking before libgit2's transport and recording the rebinding risk: rejected, the pinned transport fit and also gives
  redirect control and exact statuses.
- Allowing mapped, NAT64 or other unlisted IPv6 by using a deny list only: rejected, a forgotten range would be open.
- Refusing every redirect: rejected, hosts redirect renamed repositories and URLs without `.git`.

## Consequences
- The transport registration is process wide; the thread-static fetch session ties it to one fetch, which runs on its own thread.
- Installations that need an HTTP proxy, a NAT64-only network, or a private or self-hosted server on an internal address cannot
  sync. The last is by design.
- A custom certificate authority works only if the operating system trusts it; git's `http.sslCAInfo` is not read.
- The protocol code is ours to maintain. It is covered offline through libgit2 with a fake message handler and live against
  github.com (`TASKPILOT_LIVE_GIT=1`).
- Not tested against a real private repository: no real token is used in tests. The challenge and header are covered with a fake
  one.

## Amendment (3.5b review 1)

- **Ports (R1-09).** An allow-list entry is `host` or `host:port` (`[address]:port` for an IPv6 literal). A bare host allows
  port 443 only; another port needs the entry that names it. The Api and the Worker apply the same rule, so a stored link on a
  port that is not listed now fails with "Host not allowed". Rejected: accepting any port on an allowed host, which lets a
  project member make the Worker connect to any service of that host.
