# ADR 0165 - Push from the depth-1 clone through an own receive-pack transport

- Status: Accepted
- Date: 2026-12-27
- Implements: G0 and the transport half of G6 of the git delivery batch (`docs/orchestration/git-delivery/contract.md`)
- Amends: [0108](0108-repository-network-safety.md) ("receive-pack throws, so nothing can push" now holds for the fetch transport only)
- Relates to: [0107](0107-repository-clone-store-and-sync-worker.md), [0160](0160-every-move-to-done-queues-a-repository-sync.md)

## Context

An agent's change has to become a commit on the linked repository. The Worker has only a bare depth-1 clone, LibGit2Sharp 0.32.0
(libgit2 1.8.6) and an own HTTPS transport that can fetch. The `git` binary stays out of the product images. It was open whether
libgit2 can push from a shallow repository through a custom transport.

## Decision

Plan A: it can. The commit is made and pushed with LibGit2Sharp from objects of the depth-1 clone.

- **Transport.** `PinnedPushSubtransport` implements receive-pack and nothing else. It is registered under its own scheme,
  `taskpilot-push`. The `https` transport of the clones is unchanged and still refuses receive-pack. The address comes from
  `GitPushSession`, not from a repository's config. No redirect is followed. The caller passes the HTTP handler, so production uses
  the pinned one of ADR 0108.
- **Last line of defence.** libgit2 hands over the whole request before the transport sends it. `ReceivePackRequest.IsAllowed` accepts
  exactly one command, `<missing or base> <new commit> <the one ref>`, followed by a pack. Anything else is refused and nothing is sent.
- **Workspace.** Each push uses a temporary bare repository (`PushWorkspace`) whose `objects/info/alternates` names the clone that has
  the base commit. It also needs a copy of that clone's `shallow` file. New objects go there; the shared clone is only read.
- **Remote head.** It is read from the receive-pack advertisement of the same session, in `OnNegotiationCompletedBeforePush`, which can
  stop the push before a pack is built. The same old id then goes into the command, so the server's check closes the race.
- **Refused refs.** `OnPushStatusError` is always set. Without it a refused ref looks like a success.
- **Pack size.** The transport adds the base commit to the advertisement as a `.have` line. libgit2 leaves out only what advertised
  commits have, so without the line a base that is no longer a tip costs the whole snapshot.

## Evidence

`PushSpikeTests`, against `git http-backend` over HTTPS on loopback, on Windows (git 2.39.1) and Linux (git 2.43.0). The clone is made by
the real store with depth 1 from a repository of four commits, and each proof asserts that it is shallow.

| Question | Result |
|---|---|
| New branch; second commit on it; base only in the previous clone | Pushed, history on the server complete |
| `receive.fsckObjects=true`, then `git fsck --full --strict` | Accepted, clean |
| Branch at another commit | Conflict, no push request sent; libgit2 alone also refuses |
| Branch moved between advertisement and push | Server refuses the ref: `failed to update ref` |
| Protected ref | `hook declined`, only through the callback |
| Pack for a one-line file beside a 2 MB file | 4 objects, 410 bytes |
| The same when the base is no tip, without the `.have` line | 11 objects, 2 098 543 bytes |
| The same with the line | 4 objects, 410 bytes |
| Workspace without the `shallow` file | Every push fails: `object not found` for the parent of the base |

## Options considered

- **Plan B, a temporary fetch of one branch with full history:** not needed, so not built or measured. It would download the history for
  every delivery and count it against the size limit.
- **Plan C, commits through each host's REST API:** not needed, so not built. It would need one write path per host, leave other hosts
  without delivery and take the object format out of our hands.
- **One `https` transport that serves both sessions:** rejected. A mistake in the dispatch would let a fetch push.
- **Writing the objects into the shared clone:** rejected. It works, but it changes a clone that others read, and the next sync drops them.
- **A separate listing before the push:** rejected. One more request, and it can differ from the ids of the push.
- **Following same-host redirects as the fetch does:** rejected by G6.

## Consequences

- The clone must stay in place while a workspace borrows from it. A sync renames it, so a push has to hold the link's lock of
  `RepositoryCloneStore`. That is still to be built.
- The request is buffered in memory, up to the limit of the session. With the `.have` line that is about the size of the change.
- If the remote has lost the base commit (rewritten and pruned), it refuses the ref with `missing necessary objects`.
- A repository whose stored URL works for fetch only through a redirect (a renamed one) syncs but cannot be pushed to.
- No push to GitHub, GitLab or Bitbucket was made. The proof covers git's own server; the opt-in live test is where the hosts are checked.
