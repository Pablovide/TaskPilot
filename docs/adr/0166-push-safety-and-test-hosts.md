# ADR 0166 - Network and ref safety of the push, and test hosts

- Status: Accepted
- Date: 2026-12-27
- Implements: G4, G6 (the push), `Git__TestHosts` of G9, and C2, C4, C8, C11, C13 to C16 of the git delivery batch
  (`docs/orchestration/git-delivery/contract.md`)
- Amends: [0107](0107-repository-clone-store-and-sync-worker.md), [0108](0108-repository-network-safety.md),
  [0110](0110-git-clone-runtime-and-security.md), [0130](0130-edit-model-validation-and-diff.md),
  [0132](0132-read-only-agent-file-reader.md)
- Relates to: [0164](0164-agents-deliver-to-git.md), [0165](0165-push-from-the-shallow-clone.md)

## Context

ADR 0165 proved that the Worker can push from its depth-1 clone. The push carries a customer's token to an address that a user typed, and
puts text written by a model into the customer's repository. The end-to-end tests also need a Git host inside the compose network, which
the address filter refuses by design.

## Decision

**What is pushed is what was reviewed.** `DeliveryChangeBuilder` applies the stored edits again and compares the rendered diff with the
stored patch byte for byte. `RepositoryWriter` then compares the UTF-8 bytes of each old text with the blob at the base commit. Any
difference is `PatchMismatch` and nothing is sent. So a lost byte order mark or another encoding is refused, never rewritten.

**The tree comes from the object database.** No checkout, filter, hook or attribute takes part. A changed file keeps its mode, a new one is
100644. A change of anything but a plain file, or below a file, a symbolic link or a submodule, is refused.

**Checked three times.** The domain checks default branch and CI files at the hand-over and in the pipeline, the writer checks them again on
the request it gets, and the transport compares the outgoing bytes with the one allowed command (ADR 0165).

**The id is saved first.** The writer awaits the caller's save of the commit id before the first request. If the save fails, nothing is sent.

**The link is held.** A push holds the per-link lock of the clone store from the search for the base until the workspace is gone. The
workspace is `<linkId>.push`, one fixed name per link, so the next push, sync or delete removes what a crash left.

**The answer of the server is not trusted.** A refused ref is explained by reading the head again: moved is `BranchMoved`, unmoved is
`PushRejected`. The server's text goes to the Debug log only, on one line, cut, and without the token in clear or in Basic form. Answers have
a limit of 16 MB, because they are buffered in memory.

**Reading a head cannot write.** It uses the receive-pack advertisement, so it needs the same permission as the push. Its session names no new
commit, and the transport refuses every command of such a session.

**Time.** `Git__PushTimeoutSeconds` (120, 1 to 600) limits the whole network part of one operation, retries included. The wait for the lock
is not part of it. Only network errors are retried, twice. A cancellation by the caller throws and is not a timeout. A problem of the
Worker's own disk throws too; it is not reported as a network error.

**Test hosts.** Three settings, for the end-to-end tests only:

| Setting | Content |
|---|---|
| `Git__TestHosts` | Exact `host:port` entries, comma-separated |
| `Git__TestCertificateAuthority` | Absolute path of the test CA's certificate, readable by the Api and the Worker |
| `Git__TestApis` | `host:port\|github, gitlab or bitbucket\|https address`, comma-separated; both hosts must be entries |

- For an entry, the URL policy accepts the host, the address filter is skipped, and that CA is the only trusted root. The chain and the host
  name are still checked, and redirects, proxies and cookies stay off.
- Every other host goes through the unchanged production handler: a second handler serves the entries, chosen by the exact host and port of
  the request. There is no handler with exceptions inside.
- If any of the three is set and the environment is not Development, the Api and the Worker do not start. Every name that says the
  environment (`environment`, `ASPNETCORE_ENVIRONMENT`, `DOTNET_ENVIRONMENT`) must agree; none at all counts as not Development.
- They are read once, when the services are registered. A warning is logged at the start. They are not in `.env.example`.

## Options considered

- **A timeout per try.** Rejected: three tries of 600 s and a sync pass RabbitMQ's 30 minute consumer timeout. The staleness limit of ADR 0164
  still counts three pushes, so it is longer than needed and never too short.
- **Reading the head with the fetch transport.** Rejected: it follows redirects and reports a missing permission as an authentication failure.
- **Parsing the server's refusal text.** Rejected: each host has its own.
- **A switch that turns the address filter off.** Rejected: it would open every host, not one.
- **A certificate callback for the test hosts.** Rejected: a callback replaces the platform's decision; a chain policy only changes the root.
- **Applying the CI rule to edits that are already recorded.** Rejected: a run that resumes after the switch was turned on would fail without a
  reason. The builder refuses it with `CiFileRefused`.

## Consequences

- A sync of the same link waits for a running push, at most the push timeout, and a push waits for a running sync.
- A repository that the host answers with a redirect (a renamed one) can be synced but not pushed to: `NetworkError`.
- A push that fails because the server could not unpack it is reported as `NetworkError`.
- git's old mode 100664 becomes 100644 in the folders that are written again, as git itself does.
- An implementer that insists on a CI file ends the run as Blocked after three answers, like every other edit rule.
- A server could trick us only with its own data: it can lie about a head. It then gets a refused or a repeated push, never another ref.
- Whoever controls the Worker's environment in Development can point it at an internal host. That is why the setting stops every other
  environment.
