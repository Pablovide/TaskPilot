# WS-S report: push from the depth-1 clone

## Summary

**Plan A works.** LibGit2Sharp 0.32.0 commits on the depth-1 clone of `RepositoryCloneStore` and pushes through an own receive-pack
transport. Proven against `git http-backend` over HTTPS on Windows and Linux. Plans B and C were not needed and not tried. No push went to a
real Git service.

## Files

- Production (`src/TaskPilot.Infrastructure.Impl/Git/Push/`): `GitPushSession.cs`, `ReceivePackRequest.cs`, `PinnedPushSubtransport.cs`,
  `PushWorkspace.cs`, `GitPushRunner.cs`. Changed: `GitRuntime.cs` (one registration), `PinnedHttpsSubtransport.cs` (`IsHostRefusal` is
  `internal`; no change of behaviour).
- Tests (`src/TaskPilot.Api.Tests/Infrastructure/Git/Push/`): `GitHttpServer.cs`, `GitServerRepository.cs`, `PushSpikeTests.cs`.
- `docs/adr/0165-push-from-the-shallow-clone.md`, this report.

## Answers

1. **Commands visible before sending?** Yes. libgit2 writes the pkt-line command list and the pack into the transport stream, and the
   request is sent only when libgit2 first reads the answer. The transport compares the whole buffered request with the one allowed command.
   Test: `ACommandTheSessionDoesNotAllowIsNeverSent` (default branch, tag, other commit, delete, two commands; no POST arrives).
   `OnNegotiationCompletedBeforePush` shows the updates too, but the caller sets it, so it is no defence.
2. **Pack contents?** Only the new objects when the base is an advertised tip: commit, changed trees and blob, 4 objects and 410 bytes
   beside a 2 MB file. When the base was no tip, libgit2 sent the whole snapshot: 11 objects, 2 098 543 bytes. The transport now adds the base
   as a `.have` line and the pack is 410 bytes again. The large figure comes from a run before that line existed; no test repeats it.
3. **Remote head?** From the advertisement of the same session, in `OnNegotiationCompletedBeforePush`. `SourceObjectId` is the **old** remote
   id and `DestinationObjectId` the new one, against what the names suggest; a missing branch is the zero id. Returning false stops the push.
4. **`.git/shallow` and thin packs?**
   - Locally `shallow` is essential: without it in the workspace every push fails (`object not found`).
   - On the wire it does not appear. git's own client may send `shallow` lines before the commands
     ([protocol](https://git-scm.com/docs/gitprotocol-pack)); libgit2 sent none, and our check would refuse them. A server rejects a ref that
     needs new shallow roots unless [`receive.shallowUpdate`](https://git-scm.com/docs/git-config) is set. Ours never does, because the server has
     the history; the test server leaves the option unset and accepts.
   - The packs were not thin: `git index-pack` reads them without the base.
   - Atlassian documents [`shallow update not allowed`](https://support.atlassian.com/bitbucket-cloud/kb/pushing-to-a-remote-git-repository-from-a-bitbucket-pipeline-build-fails-with-error-shallow-update-not-allowed/)
     for pushes from Pipelines clones to some external remotes. From the above we expect not to meet it.
   - **Unproved:** any real push to GitHub, GitLab or Bitbucket. No vendor statement on depth-1 pushes was found.
5. **Writing into the shared clone?** Not measured; the overlay avoids the question. From the code: a sync replaces the clone, so the objects
   would be lost, and an open repository can block the swap on Windows. **Recommended: the temporary store with an alternate**
   (`PushWorkspace`). `APushLeavesTheSharedCloneAsItWas` compares every file before and after. The clone must not be renamed meanwhile (below).
6. **Deterministic commit id?** Yes, across two clones, with fixed author, committer, dates, message, tree and parent. Fractions of a second do
   not count; **the offset does**: the same instant in UTC gives another id. Convert `CreatedAt` to UTC before use.

**Reported ref failure (200 with `ng`).** `Network.Push` returns normally. Only `OnPushStatusError` tells: `hook declined` (protected),
`failed to update ref` (race), `missing necessary objects` (base lost). Without the callback it looks like a success.

## What WS1 can reuse

- `GitHttpServer`: `StartAsync`, `CreateHandler` (for `CreateHttpHandler`), `Url`, `Token`, `Requests` (with bodies), `Refuse(operation, status,
  location)`, `Delay`, `Before` (race), `Reset`. One interceptor per operation; the last one set wins.
- `GitServerRepository`: `Commit`, `Head`, `Configure`, `Protect`, `Git`, `TryGit`.
- The five production types. `GitPushRunner` already gives Pushed, AlreadyPushed, Conflict, Refused or Failed with a reason.

## What WS1 must still build

- **The lock.** `RepositoryCloneStore` has a private lock per link. Expose a way to hold it from finding the base until the workspace is
  disposed; otherwise a sync can rename the clone during the push. A sync then waits for at most the push timeout.
- Finding the base in the current, then the previous clone, and passing that path to `PushWorkspace.Create`.
- **Refused into Conflict or Failed.** Do not parse the server's text. Read the head again (a second push session does): moved means Conflict,
  still the old value means refused by a rule.
- `IRepositoryWriter`: tree from edits, diff check, modes, message, options, timeout, retries, token callback, logs, CI file check.
- `PushAsync` reports a cancelled token as `TimedOut`; tell a shutdown from a timeout by looking at the caller's token.
- An error of libgit2 without a reason of the session, a local disk error included, is `NetworkError`. Classify it before retrying.
- After a lost answer the outcome is unknown. A retry is safe: it ends in AlreadyPushed if the commit arrived.
- Use `PinnedConnector.CreateHandler` as the HTTP handler, and test a blocked address with it. The spike did not run that combination.
- More hostile transport tests of G9: oversized response, malformed command list.
- Deleting workspaces that a crash left behind.

## Decisions implemented

G0 in full. G6 in part: separate session types and schemes, one allowed command, no redirects. C2: plan A.

## Tests added (`PushSpikeTests`)

Required: `ANewBranchIsPushedFromAShallowClone`, `ASecondCommitIsPushedToAnExistingBranch`, `ANonFastForwardPushIsRejected`,
`ABaseFromThePreviousCloneCanBePushed`, `TheRemoteAcceptsTheObjectsWithFsck`, `TheHistoryBehindTheBaseIsIntactOnTheRemote`,
`AFetchSessionStillCannotPush`, `AReportedRefFailureIsSeenByTheCaller`.

Extra: `LibGit2RefusesANonFastForwardByItself`, `ABranchThatMovesDuringThePushIsRefusedByTheServer`,
`ACommandTheSessionDoesNotAllowIsNeverSent`, `ACommitThatIsAlreadyAtTheHeadIsNotSentAgain`, `ThePackHasOnlyTheNewObjectsWhenTheBaseIsATip`,
`ThePackHasOnlyTheNewObjectsWhenTheBaseIsNoTip`, `ABaseThatTheRemoteHasLostIsRefused`, `TheCommitIdIsTheSameInTwoClones`,
`APushLeavesTheSharedCloneAsItWas`, `ARefusedAdvertisementHasAReason` (3 cases), `APushThatTakesTooLongStops`.

No existing test or assertion was changed.

## ADRs

0165, Accepted.

## Verification

| Command (from `src/`) | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.Domain.Tests -c Release --no-build` | 2560 passed |
| `dotnet test TaskPilot.Api.Tests -c Release --no-build` | 955 passed, 32 skipped (opt-in tests) |
| `dotnet test TaskPilot.Api.Tests --filter FullyQualifiedName~PushSpikeTests` | 21 passed (run as two parallel parts, 16 + 5) |
| Linux, `dotnet test TaskPilot.Api.Tests --filter FullyQualifiedName~Infrastructure.Git` in `mcr.microsoft.com/dotnet/sdk:10.0` (`--rm`) | 332 passed, 3 skipped (live) |
| `PushSpikeTests` (4 of them) with the copy of `shallow` disabled, then restored | 4 failed, as expected |

The two test projects of the solution ran as separate parallel commands instead of one `dotnet test TaskPilot.slnx`.

NOT RUN: web checks (no web file touched), live Git tests, any push to a real host.

## DECISION items

- Own scheme for the push transport. Rejected: one `https` transport for both sessions.
- The transport adds a `.have` line for the base. Rejected: accepting packs as large as the snapshot.
- The allowed old id is "missing" or the base commit, both fixed before the push, instead of one value set after reading the head.
- 403 is `PermissionDenied`, apart from 401, because G9 tests them apart. The fetch still reports both as authentication.
- The certificate check of the test handler compares the raw certificate; there is no change to the product's TLS validation.

## Requests outside owned files

- `docs/adr/README.md`: add 0165. ADR 0108: add "amended by 0165".
- `docs/architecture/git.md`, and the comments "nothing is ever sent to a remote" (`RepositoryCloneStore`) and "nothing can write to a remote"
  (`PinnedHttpsSubtransport`): they now hold for the fetch path only.
- Settings help text: a renamed repository, or an address that the host redirects, syncs but cannot be pushed to. Whether an address without
  `.git` is redirected on push was not checked for any host.
