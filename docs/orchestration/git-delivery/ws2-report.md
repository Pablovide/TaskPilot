# WS2 report: pull request adapters

## Review fixes

- A: replaced the previous regex cleaning pipeline with rune-based control/format removal (including supplementary format runes and lone surrogates), CRLF normalization, surrogate-safe input cutting, line indentation protection, and one character pass that escapes all ASCII punctuation and inserts mention/issue/URL separators. The configured HTTPS task link stays a working address on its own line. The body caps source sections at 5,000 characters and always keeps its review sentence and run id within 60,000 characters. Added `NoCleaningStepCanBeBypassed` (including `Resolves: #3`), `GitLabQuickActionsAreNotRun`, `FileNamesAndLineBreaksAreKept`, `FormatCharactersAndLoneSurrogatesAreRemoved`, `TheTaskLinkIsAWorkingAddress`, and `TheReviewSentenceAndRunIdAreNeverCut`; updated the validation test to compare rendered text after unescaping.
- B: open PR/MR body or description is checked for the run id before comments are scanned. Added `ACrashAfterTheCreateAddsNoComment` for all three vendors.
- C: result URLs are built from the linked repository authority/path and the API response number; response URLs are ignored. Added `TheAddressIsBuiltFromTheLink` and `ALinkWithAnotherCaseWorks`; updated `AForeignUrlInTheAnswerIsNotReturned` to assert that the foreign answer URL is never returned.
- D: null/missing source repository is treated as a fork, and malformed individual response items are skipped. Added `APullRequestOfADeletedForkIsSkipped` for GitHub and Bitbucket.
- E/F: GitHub `403` rate-limit headers use the retry path; non-caller `OperationCanceledException` maps to unavailable. Added `AForbiddenRateLimitIsRateLimited` and `AConnectTimeoutIsUnavailable`.
- G: Bitbucket pull request/comment page length is 50; each list follows `next` presence, and query-language quotes and backslashes in branch names are escaped. Added `BitbucketPagesByNext`. The official endpoint documents `pagelen` as an integer but does not publish a maximum, so 50 is the conservative value used for the list.
- H: retained `GitHostVendor`, split the orchestration interface and each vendor adapter into separate files, and moved `PullRequestBodyBuilder` into its own file. `PullRequestClient` contains no host-specific nested ternary mapping.

## Summary

Implemented GitHub, GitLab, and Bitbucket Cloud pull request adapters. The adapters find an open same-repository request for the exact source and target branches, add one idempotent run comment, create when needed, handle create races, bound pagination and response sizes, map failures to C12, and build returned URLs from the linked repository and answer number. Added the fixed body builder and neutralization rules, token guidance, ADR 0167, and integration with WS1's shared host connection handler and fake API resolver.

## Files

- `src/TaskPilot.Infrastructure.Impl/PullRequests/PullRequestClient.cs`
- `src/TaskPilot.Infrastructure.Impl/PullRequests/IPullRequestAdapter.cs`
- `src/TaskPilot.Infrastructure.Impl/PullRequests/GitHubPullRequestAdapter.cs`
- `src/TaskPilot.Infrastructure.Impl/PullRequests/GitLabPullRequestAdapter.cs`
- `src/TaskPilot.Infrastructure.Impl/PullRequests/BitbucketPullRequestAdapter.cs`
- `src/TaskPilot.Infrastructure.Impl/PullRequests/PullRequestBodyBuilder.cs`
- `src/TaskPilot.Infrastructure.Impl/PullRequests/PullRequestServiceCollectionExtensions.cs`
- `src/TaskPilot.Infrastructure.Impl/InfrastructureServiceCollectionExtensions.cs` (own registration extension hookup)
- `src/TaskPilot.Api.Tests/Infrastructure/PullRequests/PullRequestClientTests.cs`
- `docs/adr/0167-pull-request-adapters-and-content.md`
- `docs/dev/running-locally.md` (token section)
- `docs/orchestration/git-delivery/ws2-report.md`

## Decisions implemented

- G5/C10: only an open same-repository PR/MR for exact source and target branches is reused; run id in PR body and comment prevents duplicate comments across retries; create conflict triggers one last lookup.
- G5: stop after 10 pages; GitHub and GitLab request 100 items per page and Bitbucket requests 50. Use the fixed body with proposal validation preserved when rendered, bounded sections/body, and punctuation escaping with issue/mention/address separators.
- G5/G6: construct returned URLs from the linked repository and response number; ignore the response URL.
- G6: production API origins remain adapter constants. The client uses `IGitHostConnections.CreateHandler()`; configured test hosts use only the `GitHostApi` returned by `FindTestApi`, whose vendor selects the adapter. `Supports` recognizes only known vendor hosts or hosts with that exact configured test API.
- C12: preserve fixed delivery failure codes and vendor-neutral result text; honor `Retry-After` seconds/date and GitHub reset epoch only when the wait fits the 60-second attempt window.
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
- `TheTaskLinkIsAWorkingAddress`
- `MentionsAreNeutralised`
- `ClosingKeywordsAreNeutralised`
- `HtmlAndHiddenTextAreEscaped`
- `LongSectionsAreCut`
- `ControlCharactersAreRemoved`
- `FormatCharactersAndLoneSurrogatesAreRemoved`
- `TheValidationLineIsExactlyTheOneOfTheProposal`
- `TheTokenIsInNoLogResultOrException`
- `ATestHostUsesTheFakeApiAndNoOtherHostDoes`
- `NoCleaningStepCanBeBypassed`
- `FormatCharactersAndLoneSurrogatesAreRemoved`
- `TheTaskLinkIsAWorkingAddress`
- `GitLabQuickActionsAreNotRun`
- `FileNamesAndLineBreaksAreKept`
- `TheReviewSentenceAndRunIdAreNeverCut`
- `ACrashAfterTheCreateAddsNoComment`
- `TheAddressIsBuiltFromTheLink`
- `ALinkWithAnotherCaseWorks`
- `APullRequestOfADeletedForkIsSkipped`
- `AForbiddenRateLimitIsRateLimited`
- `AConnectTimeoutIsUnavailable`
- `BitbucketPagesByNext`

Fake response shapes follow the examples and response fields in the vendor docs: GitHub's list/create pull request and issue-comment endpoints; GitLab's list/create merge request and note endpoints; Bitbucket's list/create pull request and comment endpoints. The tested host and payload examples are linked in ADR 0167.

## ADR

- ADR 0167, accepted: pull request adapter behavior, content safety, bounded work, fixed API origins, permissions, Bitbucket authentication documentation conflict, and review fixes A-H.

## Verification

Commands run after integrating the latest `feat/git-delivery` tip (from `src/` unless stated):

- `git merge feat/git-delivery` — fast-forwarded to `c1248b4`, including the `50ad740 merge: git delivery pull requests` integration; no conflicts.
- `dotnet test TaskPilot.Api.Tests/TaskPilot.Api.Tests.csproj -c Release --filter FullyQualifiedName~PullRequestClientTests` — passed 96, failed 0, skipped 0.
- `dotnet build TaskPilot.slnx -c Release` — passed, 0 warnings and 0 errors.
- `dotnet format TaskPilot.slnx --verify-no-changes` — passed, exit 0.
- `dotnet test TaskPilot.slnx -c Release` — passed: Domain.Tests 2,695 passed; Api.Tests 1,210 passed and 38 skipped; 3,905 passed and 38 skipped overall.
- `git diff --check` — passed, no whitespace errors.
Intermediate verification attempts and fixes: the first post-refactor focused test compile found missing PullRequestNumber implementations and then accessibility/format analyzer issues; these were corrected before the final 96-test pass. A focused run caught the mention assertion's expected escape string and Supports not checking FindTestApi; both were fixed and the rerun passed. The first format verification found mixed line endings from scripted test edits; the test file was normalized to LF and final format verification passed. The final full suite and totals above include the new task-link and supplementary-format/lone-surrogate cases.

## Requests outside owned files

None. `InfrastructureServiceCollectionExtensions.cs` was changed only to call this workstream's own registration extension as allowed by the brief. No real Git service was accessed for writes, and no credentials were read or used.
