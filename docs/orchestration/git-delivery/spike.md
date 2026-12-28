# WS-S - Spike: push from the depth-1 clone (agent: Claude Code)

Read `docs/orchestration/git-delivery/shared-rules.md` and `contract.md` first; both are part of this brief. Then ADRs 0107, 0108, 0160, `docs/architecture/git.md`,
all of `src/TaskPilot.Infrastructure.Impl/Git/**` and its tests in `src/TaskPilot.Api.Tests/Infrastructure/Git/**`. Only G0 is your job. ADR: 0165.

## Question

Can LibGit2Sharp 0.32.0 create a commit in the bare depth-1 clone that `RepositoryCloneStore` makes, and push it through a custom smart subtransport that
implements receive-pack? If not, plan B (temporary full-history bare fetch of one branch), then plan C (host REST APIs). Take the first that works.

## You OWN

- `src/TaskPilot.Api.Tests/Infrastructure/Git/Push/**`: the test server and the spike tests. This server is reused by WS1, so make it a clean fixture:
  - Kestrel on loopback, HTTPS with a certificate made in memory, `git http-backend` as CGI (Git for Windows and Linux), a bare repository per test with
    `http.receivepack=true`, Basic authentication with a recognisable fake token and a 401 challenge.
  - It can be told to: record requests, refuse with a given status, delay, move a branch between the advertisement and the push (race), refuse a ref
    (protected branch, through `receive.denyNonFastForwards`, a hook or a config).
  - It is reached through the existing seam (`CreateHttpHandler`): a handler that trusts exactly this certificate. The address filter does not change.
- ADR 0165 (`docs/adr/0165-*.md`) and `spike-report.md`.
- Production code: only the minimum the proof needs. Prefer a new push session and a push transport kept apart from the fetch code (G6), as `internal` types, so that
  WS1 can finish them. A fetch session must still be unable to push, and the existing tests stay green. Do not build the writer, the options or the domain.

## Prove (tests named; a report that misses one is sent back)

`ANewBranchIsPushedFromAShallowClone`, `ASecondCommitIsPushedToAnExistingBranch`, `ANonFastForwardPushIsRejected`, `ABaseFromThePreviousCloneCanBePushed` (the
base commit is no longer a tip on the server's branch; new branch from it), `TheRemoteAcceptsTheObjectsWithFsck` (`receive.fsckObjects=true`, then `git fsck` on the
server), `TheHistoryBehindTheBaseIsIntactOnTheRemote`, `AFetchSessionStillCannotPush`, `AReportedRefFailureIsSeenByTheCaller` (the server answers 200 with `ng` in
report-status: how does LibGit2Sharp tell us?).

The clone must be really shallow: made by the store over HTTPS with depth 1 against your server, from a repository with several commits. Assert it.

## Also answer, with evidence, because WS1 designs on it

1. How are the receive-pack commands (old id, new id, ref) visible to the transport, so that it can parse and refuse them before anything is sent?
2. Which objects does the pack contain (only the new ones, or more)? Size for a small change in a repository with a big file.
3. How to read the remote head of one branch: from the receive-pack advertisement of the same session, or a separate listing?
4. Do `.git/shallow` and the thin pack matter to real servers (GitHub, GitLab, Bitbucket documentation or known behaviour)? Say what stays unproved.
5. Does writing objects into the shared clone harm a concurrent reader or the next sync? Is a temporary object store with an alternate better? Recommend one.
6. Is the commit id deterministic when author, committer, dates (with offset), message, tree and parent are fixed? Test it across two clones.

ADR 0165: chosen plan, evidence, discarded plans with their reasons. `spike-report.md`: the answers, and exactly what WS1 can reuse and must still build.
