# WS2 report: pull request adapters

## Summary

Implemented GitHub, GitLab, and Bitbucket Cloud pull request adapters. The adapters find an open same-repository request for the exact source and target branches, add one idempotent run comment, create when needed, handle create races, bound pagination and response sizes, map failures to C12, and validate returned URLs against the linked repository. Added the fixed body builder and neutralization rules, token guidance, ADR 0167, and integration with WS1's shared host connection handler and fake API resolver.

## Files

- `src/TaskPilot.Infrastructure.Impl/PullRequests/PullRequestClient.cs`
- `src/TaskPilot.Infrastructure.Impl/PullRequests/PullRequestServiceCollectionExtensions.cs`
- `src/TaskPilot.Infrastructure.Impl/InfrastructureServiceCollectionExtensions.cs` (own registration extension hookup)
- `src/TaskPilot.Api.Tests/Infrastructure/PullRequests/PullRequestClientTests.cs`
- `docs/adr/0167-pull-request-adapters-and-content.md`
- `docs/dev/running-locally.md` (token section)
- `docs/orchestration/git-delivery/ws2-report.md`

## Decisions implemented

- G5/C10: only an open same-repository PR/MR for exact source and target branches is reused; run id in PR body and comment prevents duplicate comments across retries; create conflict triggers one last lookup.
- G5: stop after 10 pages of 100; use the fixed body with the proposal validation text, bounded sections/body, and neutralization for mentions, issue closing syntax/URLs, raw HTML/comments, hidden Markdown, and images.
- G5/G6: reject malformed, foreign-authority, and wrong-repository-path returned URLs.
- G6: production API origins remain adapter constants. The client uses `IGitHostConnections.CreateHandler()`; configured test hosts use only the `GitHostApi` returned by `FindTestApi`, whose vendor selects the adapter. `Supports` recognizes only known vendor hosts or hosts with that exact configured test API.
- C12: preserve fixed delivery failure codes and vendor-neutral result text; honor `Retry-After` seconds or date only when it fits the 60-second attempt window.
- DECISION: a per-attempt timer cannot use an exact remaining domain timeout because the port does not expose it; the adapter uses its fixed 60-second budget.
- DECISION: GitHub fork identity compares source and target repository full names; GitLab compares project ids; Bitbucket's PR repository endpoint is repository-local.
- DECISION: unsupported path shapes are rejected before sending a request.
- DECISION: official Atlassian documentation conflicts: the personal API-token guide explicitly documents Bearer, while the REST authentication reference says Basic with email and token. Keep Bearer as the only REST scheme, since the personal API-token guide explicitly documents it; continue recommending a repository access token with `repository:write` and `pullrequest:write`.

## Tests added

All named tests below passed. The host theories exercise GitHub, GitLab, and Bitbucket response shapes; status theory exercises each listed status for all three hosts.

- `CreatesAPullRequest`
- `ReusesTheOpenPullRequestAndCommentsOnce`
- `ARetryWithTheSameRunAddsNoSecondComment`
- `IgnoresClosedAndMergedPullRequests`
- `IgnoresAPullRequestFromAFork`
- `ACreateThatAlreadyExistsLooksAgain`
- `StatusesMapToFixedCodes` (401, 403, 404, 409, 422, 429, 500, 503)
- `RetryAfterIsRespectedWithinTheTimeLeft`
- `MalformedJsonIsUnavailable`
- `AnOversizedAnswerIsUnavailable`
- `AForeignUrlInTheAnswerIsNotReturned`
- `ARedirectIsNotFollowed`
- `ABlockedAddressIsRefused`
- `TheTokenIsSentOnlyToTheApiHostInTheHeader`
- `RepositoryPathsAreParsed`
- `AnUnsupportedHostIsSaid`
- `TheBodyHasEverySectionInOrder`
- `TheBodyOmitsWhatIsNotSet`
- `MentionsAreNeutralised`
- `ClosingKeywordsAreNeutralised`
- `HtmlAndHiddenTextAreEscaped`
- `LongSectionsAreCut`
- `ControlCharactersAreRemoved`
- `TheValidationLineIsExactlyTheOneOfTheProposal`
- `TheTokenIsInNoLogResultOrException`
- `ATestHostUsesTheFakeApiAndNoOtherHostDoes`

Fake response shapes follow the examples and response fields in the vendor docs: GitHub's list/create pull request and issue-comment endpoints; GitLab's list/create merge request and note endpoints; Bitbucket's list/create pull request and comment endpoints. The tested host and payload examples are linked in ADR 0167.

## ADR

- ADR 0167, accepted: pull request adapter behavior, content safety, bounded work, fixed API origins, permissions, and Bitbucket authentication documentation conflict.

## Verification

Commands run after integrating WS1 (from `src/` unless stated):

- `git branch --list; git log --all --oneline --grep="merge: git delivery writer"; git status --short --branch` — found local `feat/git-delivery` at `77f9d59 merge: git delivery writer`; WS2 branch selected, changes remained uncommitted.
- `git merge feat/git-delivery` — fast-forwarded WS2 branch to `77f9d59`; no conflict.
- `dotnet test TaskPilot.Api.Tests/TaskPilot.Api.Tests.csproj -c Release --filter FullyQualifiedName~PullRequestClientTests` — after correcting a compile error in the test helper, passed 72, failed 0, skipped 0.
- `dotnet build TaskPilot.slnx -c Release` — passed, 0 warnings and 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes` — passed, exit 0.
- `dotnet test TaskPilot.slnx -c Release` — passed: Domain.Tests 2,676 passed; Api.Tests 1,139 passed and 35 skipped; 3,815 passed, 35 skipped overall.
- `dotnet test TaskPilot.slnx -c Release --no-build --verbosity quiet` — passed with the same totals: Domain.Tests 2,676 passed; Api.Tests 1,139 passed and 35 skipped.

Earlier project checks before the WS1 integration also passed: `dotnet restore TaskPilot.Infrastructure.Impl/TaskPilot.Infrastructure.Impl.csproj`, `dotnet build TaskPilot.Infrastructure.Impl/TaskPilot.Infrastructure.Impl.csproj -c Release --no-restore`, `dotnet restore TaskPilot.Api.Tests/TaskPilot.Api.Tests.csproj`, `dotnet build TaskPilot.Api.Tests/TaskPilot.Api.Tests.csproj -c Release --no-restore`, `dotnet build TaskPilot.slnx -c Release`, `dotnet format TaskPilot.slnx --verify-no-changes`, and `dotnet test TaskPilot.slnx -c Release --no-build`. The infrastructure and API test project builds had 0 warnings and 0 errors. The pre-integration focused PR test run passed 71 tests. A post-integration focused run first exposed a `Uri.Value` test-helper compile error; it was corrected and the rerun passed as recorded above.

## Requests outside owned files

None. `InfrastructureServiceCollectionExtensions.cs` was changed only to call this workstream's own registration extension as allowed by the brief. No real Git service was accessed for writes, and no credentials were read or used.
