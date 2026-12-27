# WS2 - Pull requests (agent: Codex; Claude Code if it hits its quota)

Read `docs/orchestration/git-delivery/shared-rules.md`, `contract.md` (G5, G6, C10, C12) and `ws0-report.md` first; they are part of this brief. ADR: 0167 (pull request adapters and content rules).
WS1, WS3 and WS4 work in parallel. GitHub complete, tested and committed before the other two.

## You OWN

- `src/TaskPilot.Infrastructure.Impl/PullRequests/**` (new), its tests `src/TaskPilot.Api.Tests/Infrastructure/PullRequests/**`, your own registration extension method, ADR 0167,
  the token section of `docs/dev/running-locally.md`. Nothing in `Infrastructure.Impl/Git/**` (WS1).

## Work

1. Read the official REST documentation of GitHub, GitLab and Bitbucket Cloud (public pages, read only) for: list open pull requests by source and target branch, create, list comments, add a
   comment, authentication, required permissions, error and rate-limit answers. Quote the page URL of each endpoint in ADR 0167. Do not write an endpoint from memory.
2. `IPullRequestClient` with one adapter per host. API base addresses are constants. The connection uses `PinnedConnector.CreateHandler` (exists today), no redirects, a response cap of 1 MB, the attempt's token.
   The handler and the base address come in through a small internal seam (host -> base address, handler factory) that tests and WS1's test hosts can replace.
3. Repository path from the link URL: owner/name with or without `.git`, trailing slash; nested groups on GitLab (URL-encoded project id); anything else is `PullRequestRejected` without a request.
4. Find, reuse with one comment, or create, as in G5 and C10. Races: a create that answers "already exists" looks again once. Lists are paged up to a fixed limit; the limit is written down.
5. Pure body and comment builder (G5): fixed template, caps per section and in total, below every host's limit. Neutralise `@` mentions, issue references with closing keywords (`fixes #1`, `closes owner/repo#1`,
   `resolves GL-1`, URLs of issues), raw HTML and HTML comments, and Markdown that could hide text or load an image. What the reviewer reads must stay readable.
6. The pull request URL: built or checked by us; https, the link's own host, the link's own repository path. A foreign one from the answer is never returned.
7. Errors by code (C12); `Retry-After` in seconds or as a date is respected only when it fits in the time left, else `RateLimited`. Vendor text goes to the Debug log only, without the token.
8. `running-locally.md`: how to create each token, the exact permissions, and whether a Bitbucket personal API token fits our user name rule (`RepositoryCloneStore.UsernameFor`).

## Tests (named; a report that misses one is sent back). Each as a theory over the three hosts unless it says otherwise.

`CreatesAPullRequest`, `ReusesTheOpenPullRequestAndCommentsOnce`, `ARetryWithTheSameRunAddsNoSecondComment`, `IgnoresClosedAndMergedPullRequests`, `IgnoresAPullRequestFromAFork`,
`ACreateThatAlreadyExistsLooksAgain`, `StatusesMapToFixedCodes` (401, 403, 404, 409, 422, 429, 500, 503), `RetryAfterIsRespectedWithinTheTimeLeft`, `MalformedJsonIsUnavailable`, `AnOversizedAnswerIsUnavailable`,
`AForeignUrlInTheAnswerIsNotReturned`, `ARedirectIsNotFollowed`, `ABlockedAddressIsRefused`, `TheTokenIsSentOnlyToTheApiHostInTheHeader`, `RepositoryPathsAreParsed` (theory), `AnUnsupportedHostIsSaid`,
`TheBodyHasEverySectionInOrder`, `TheBodyOmitsWhatIsNotSet`, `MentionsAreNeutralised`, `ClosingKeywordsAreNeutralised`, `HtmlAndHiddenTextAreEscaped`, `LongSectionsAreCut`, `ControlCharactersAreRemoved`,
`TheValidationLineIsExactlyTheOneOfTheProposal`, `TheTokenIsInNoLogResultOrException`.
Fake answers have the shape of the documentation's examples; say for each where it comes from.
