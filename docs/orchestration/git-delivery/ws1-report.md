# WS1 report: writer, push safety and test hosts

## Summary

The Worker can turn the stored proposal of a run into one commit and push it, or read the head of one branch. Every named test exists and
passes. **Nothing calls it yet**: the flow is WS3. With agent push off, the pipeline, its prompts and the patch are unchanged. No push and no
write to a real Git service took place, and no credential of this machine was used.

## Files

- `Infrastructure.Impl/Git`: `GitTestHosts`, `GitHostConnections`, `Push/{RepositoryWriter, DeliveryTree,
  RepositoryWriterServiceCollectionExtensions}` (new); `RepositoryCloneStore`, `GitOptions`, `PinnedConnector`, `RepositoryUrlPolicy`,
  `RepositoryCloneServiceCollectionExtensions`, `Files/RepositoryFileReader` and the five spike types (changed).
- `Domain.Impl`: `Agents/Deliveries/DeliveryChangeBuilder` and its registration (new); `EditSet`, `PipelineRunHandler` (changed).
- `Program.cs` of the Worker (two registrations, the warning) and of the Api (the warning).
- `docs/architecture/git.md`, ADR 0166, header notes of 0107, 0108, 0110, 0130, 0132.

## For the other streams

**WS2: `IGitHostConnections`** (internal, `TaskPilot.Infrastructure.Git`, a singleton)
- `CreateHandler()`: a new handler with all the rules of `PinnedConnector.CreateHandler`. Use it instead of that one. It knows the test hosts by
  itself, so there is one handler for every host. A blocked address throws with a `HostNotAllowedException` inside.
- `FindTestApi(RepositoryUrl)`: `GitHostApi(Vendor, BaseAddress)` for a test host, else null; then the adapter's own constant applies. `Supports`
  must also be true when it is not null.

**WS3**
- `AddDeliveryChangeBuilder()` and `AddRepositoryWriter()` are already in the Worker's `Program.cs`.
- Order: with a saved commit id call `ReadHeadAsync` first (C15), then `BuildAsync`, then `PushAsync`.
- `PushAsync` holds the link while it awaits `saveCommit`. The callback must not start or wait for a sync of the same link.
- Exceptions: `OperationCanceledException` on shutdown, `IOException` for this machine's disk, and whatever `saveCommit` throws.
- `BuildAsync` reads without the lock. A sync that swaps the clone at that moment can give `BaseNotAvailable` although the base exists; a
  manual retry solves it.

**WS5, compose override**
- Set `Git__TestHosts`, `Git__TestCertificateAuthority` (readable in the Api and the Worker) and `Git__TestApis`; the formats are in ADR 0166.
- A test host gets the user name `x-access-token`, whatever vendor it plays.

## Decisions implemented

G4, G6 (push, CI files), G9 (`Git__TestHosts`, writer and transport tests); C2, C4 (id saved before the push), C11, C13, C14, C15, C16. Of C8 only
the branch, host and CI checks of the writer; the rest is WS3.

## Tests added

- `RepositoryWriterTests`: all 26 named writer tests and `TheTokenNeverLeavesTheAuthorizationHeader`. Extra: `ALostAnswerIsFoundAtTheHead`,
  `AMissingBranchHasNoHead`, `AHostThatIsNoLongerAllowedIsRefused`, `ATokenThatCannotBeDecryptedIsAuthenticationFailed`,
  `AProblemOfThisMachineIsThrownAndNotRetried`.
- `PushTransportTests`: all 10 named transport tests.
- `GitTestHostsTests`: the 4 named ones; `TestHostsStopTheStartOutsideDevelopment` starts the built Api and Worker programs. Extra:
  `EveryTestOptionIsRefusedWhenAnyNameOfTheEnvironmentIsNotDevelopment`, `ATestHostDoesNotFollowRedirects`,
  `ATestHostNamesTheApiThatStandsInForAVendor`, `AnInvalidValueIsRefused`, `TestHostsAreAnnouncedOnceAtTheStart`.
- `CiFileRuleTests`: `CiFilesAreRefusedOnlyWithAgentPush`, `CiRefusalReachesTheImplementerAsFeedback`; extra
  `WithoutAgentPushACiFileIsStillProposed`. The Minimal golden prompts and their test are untouched and pass.
- `DeliveryChangeBuilderTests`: 6 tests of the builder. `GitOptionsTests`: `TheLongestPushTimeoutAndAnotherCommitEmailAreValid`.

`AMalformedCommandListIsRefused` tests the parser directly, because libgit2 cannot be made to write such a list.

### Existing tests changed

| Test | Change | Reason |
|---|---|---|
| `GitOptionsTests` | 301 to 601 is the first refused push timeout; invalid addresses added | brief, point 4 |
| `CloneStoreHarness`, `LiveGitTests`, `LiveGitContextTests` | the store gets `IGitHostConnections` instead of a resolver | one seam for all connections |
| `GitHttpServer`, `GitServerRepository` | helpers added; the test commit message is `Change` | file modes, lost answers, own answers |

## ADRs

0166 (Accepted).

## Verification

From `src/`.

| Command | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --no-restore --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.Domain.Tests -c Release --no-build` | 2676 passed, 0 failed, 0 skipped |
| `dotnet test TaskPilot.Api.Tests -c Release --no-build`, without `Infrastructure.Git` | 627 passed, 0 failed, 32 skipped |
| the same, only `Infrastructure.Git` | 440 passed, 0 failed, 3 skipped |
| Linux (`mcr.microsoft.com/dotnet/sdk:10.0`, `--rm`), `Infrastructure.Git` | 440 passed, 0 failed, 3 skipped, in two parallel parts (88 + 352) |
| `RepositoryWriterTests` with five rules broken on purpose (lock, UTC, moved or refused, shutdown, parents), then restored | 8 failed, as expected |

The suite ran as three commands, not as one `dotnet test TaskPilot.slnx`.

**Not run:** the 35 skipped opt-in tests (live PostgreSQL, live model, public repository), the web checks (no web file touched), the compose
stack, and any push to GitHub, GitLab or Bitbucket.

## DECISION items

All are in ADR 0166.

- `Git__PushTimeoutSeconds` goes up to 600 as the brief says, and limits a push with its retries. WS0 had 300 for one try, to stay below
  RabbitMQ's 30 minutes. `AgentDeliveryTiming` still counts three pushes; that only makes a delivery stale later.
- The CI rule applies to new answers of the implementer, not to edits already recorded when a run resumes.
- The builder refuses a CI path in any stored edit, even if the edits cancel out.
- Every source that names the environment must say Development for test hosts.
- A failure of the Worker's own disk throws `IOException` instead of becoming `NetworkError`.
- A redirect stays `NetworkError` (retried), as the spike had it.

## Requests outside owned files

- `docs/adr/README.md`: row for 0166; notes of 0107, 0108, 0110, 0130, 0132.
- `AgentDeliveryTiming.From`: its comment says that an attempt pushes `PushTries` times, each with the timeout. The timeout now covers all tries:
  reword it, or count one push.
- `docker-compose.yml`, `.env.example`: `Git__PushTimeoutSeconds`, `Git__CommitEmail`. Not the three test settings.
- `ChangeProposal.cs`, `ProposedEdit.cs`, `IRepositoryFileReader.cs`: comments that cite ADR 0009 or say that nothing applies an edit.
- Settings help text (WS4): a renamed repository syncs but cannot be pushed to; existing workflows may run on the push.
