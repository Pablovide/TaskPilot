# ADR 0167: Pull request adapters and content rules

Status: Accepted

## Context

Agent delivery needs a pull request on GitHub, GitLab, or Bitbucket Cloud. The linked repository URL selects the host; API calls use fixed HTTPS API origins and the shared `IGitHostConnections` handler, with redirects disabled and a 1 MiB response cap. Explicitly configured Git test hosts select a fake API base and vendor through `FindTestApi`; all other hosts use their adapter's fixed API origin. The token is decrypted only for the API call and is sent only in the authorization header to that API origin. The application does not merge, approve, close, assign reviewers, label, or edit an existing pull request.

## Decision

The adapters search only open requests with the exact source and target branches, same-repository source, and correct host state. They reuse one and add a run comment once; the run id in the body and comments makes retries idempotent. A create conflict triggers one final search. Each listing stops after ten pages of 100 results.

The fixed body includes task link when configured, plan, optional design notes, the proposal validation text, model, token counts, reported cost, the review sentence, and a final run id. The configured HTTPS task link is constructed from the setting and task identifiers and appears as a working address on its own line. Dynamic text removes control and Unicode format runes, including supplementary-plane format characters and invalid lone surrogates, normalizes CRLF to LF, and is cut at 5,000 source characters per section without splitting a surrogate pair. Leading indentation is changed to non-breaking spaces. A single pass backslash-escapes every ASCII punctuation character and inserts zero-width separators after mentions, issue references, GH issue keys, and inside addresses. This prevents Markdown links/formatting and GitLab quick actions while preserving line breaks and file names; the proposal validation text is unchanged when rendered. Worst-case escaped sections still leave the final review sentence and run id inside the 60,000-character body limit.

Returned URLs are built from HTTPS, the linked repository's authority and path (without `.git`), the adapter path segment, and the returned pull request number. The answer's URL is ignored. The error mapping is 401/403/404 permission denied (the push has just worked, so a 404 means that the token may not see the pull requests) except GitHub rate-limit 403s (remaining = 0 or Retry-After); 409/422 rejected; 429 rate limited; 5xx unavailable; other 4xx rejected. Retry-After seconds/date or the GitHub reset epoch is waited only when it fits in the 60-second pull request attempt; otherwise RateLimited is returned. A connect timeout that does not cancel the caller is PullRequestUnavailable.

## Official REST documentation

The API base URLs are `https://api.github.com/`, `https://gitlab.com/api/v4/`, and `https://api.bitbucket.org/2.0/`.

### GitHub

- List pull requests (filter `state`, `head`, `base`, pagination): https://docs.github.com/en/rest/pulls/pulls#list-pull-requests
- Create a pull request: https://docs.github.com/en/rest/pulls/pulls#create-a-pull-request
- List issue comments (pull request conversation comments): https://docs.github.com/en/rest/issues/comments#list-issue-comments
- Create an issue comment: https://docs.github.com/en/rest/issues/comments#create-an-issue-comment
- Authentication and fine-grained permissions: https://docs.github.com/en/rest/authentication/authenticating-to-the-rest-api
- Rate limits and error responses: https://docs.github.com/en/rest/using-the-rest-api/rate-limits-for-the-rest-api

The fine-grained token needs repository Contents: read and write and Pull requests: read and write. The documented pull request read permission is needed for listing; write permits create. Rate limits use `Retry-After` for secondary limiting where supplied; primary limits expose reset headers. GitHub does not document a universal retry duration, so TaskPilot observes `Retry-After` only.

### GitLab

- List project merge requests, including source, target and state: https://docs.gitlab.com/api/merge_requests/#list-project-merge-requests
- Create a merge request: https://docs.gitlab.com/api/merge_requests/#create-mr
- List merge request notes: https://docs.gitlab.com/api/notes/#list-all-merge-request-notes
- Create a merge request note: https://docs.gitlab.com/api/notes/#create-a-merge-request-note
- Authentication: https://docs.gitlab.com/api/rest/authentication/
- Rate limits and `429`/`Retry-After`: https://docs.gitlab.com/api/rest/#status-codes

The token needs `api` for the REST endpoints and `write_repository` for the push. GitLab documents `PRIVATE-TOKEN` for personal, project, and group access tokens; OAuth bearer is also supported. GitLab returns 401 for invalid credentials, 403 for insufficient scope, and 429 with `Retry-After` when rate limited.

### Bitbucket Cloud

- List pull requests (state and query filters): https://developer.atlassian.com/cloud/bitbucket/rest/api-group-pullrequests/#api-repositories-workspace-repo-slug-pullrequests-get
- Create a pull request: https://developer.atlassian.com/cloud/bitbucket/rest/api-group-pullrequests/#api-repositories-workspace-repo-slug-pullrequests-post
- List pull request comments: https://developer.atlassian.com/cloud/bitbucket/rest/api-group-pullrequests/#api-repositories-workspace-repo-slug-pullrequests-pull-request-id-comments-get
- Create a pull request comment: https://developer.atlassian.com/cloud/bitbucket/rest/api-group-pullrequests/#api-repositories-workspace-repo-slug-pullrequests-pull-request-id-comments-post
- Authentication and access-token scopes: https://developer.atlassian.com/cloud/bitbucket/rest/intro/#authentication
- Rate limits: https://developer.atlassian.com/cloud/bitbucket/rest/intro/#rate-limits

Use a repository access token with `repository:write` and `pullrequest:write` (and read access implicit in write). The Bitbucket REST authentication reference lists those repository access token scopes. Atlassian's [personal API-token guide](https://support.atlassian.com/bitbucket-cloud/docs/using-api-tokens/) says “Bitbucket also supports Bearer authentication” and shows `Authorization: Bearer {api_token}`; it also shows Basic using account email and token, and `x-token-auth` for Git commands. The [Bitbucket REST authentication reference](https://developer.atlassian.com/cloud/bitbucket/rest/intro/#authentication-methods) says “To authenticate with an API token, use Basic HTTP Authentication,” with the Atlassian email as username and token as password. The official pages conflict on REST authentication for personal API tokens. Since the personal API-token guide explicitly documents Bearer for `{api_token}`, TaskPilot's single REST scheme, Bearer, is documented for personal API tokens; the repository access token remains the recommendation because its required scopes are directly documented in the REST reference. Personal API tokens use endpoint-specific scopes such as `read:repository:bitbucket` and `write:repository:bitbucket`, not the repository access-token scope spelling. Bitbucket can return 429 and rate-limit headers; `Retry-After` is honored when present and fitting the attempt.

## Consequences

Unknown allow-listed Git hosts are push-only unless they are an explicitly configured test host with a matching fake API entry. Lists are bounded to 1,000 records. If a matching open pull request cannot be identified within that bound, the adapter may create a duplicate; this fixed resource limit is preferable to an unbounded API attempt. The host response is never trusted to choose a returned URL.

## Decisions

- DECISION: use a 60-second pull request attempt budget, matching the fixed delay boundary used by the adapter. A domain-supplied remaining timeout is not in the port; a separate per-attempt timer would be a contract change. Retry-After over the remaining 60 seconds yields RateLimited.
- DECISION: GitHub's fork identity is checked by matching source and target repository full names. Bitbucket source is repository-local by endpoint. GitLab checks source and target project ids.
- DECISION: unsupported repository path forms are rejected before creating an HTTP request.
- DECISION: GitHub and Bitbucket source repository null/missing means a deleted fork, so that item is skipped. Any single pull request item with an unexpected JSON shape is skipped and does not fail the whole listing.
- DECISION: Bitbucket pull request and comment lists request 50 items, and pagination continues only while `next` is present. The REST endpoint declares `pagelen` as an integer but does not state its maximum; 50 is used as the conservative value requested in review.
- DECISION: the pull request URL is assembled from the linked URL and number, so host response URLs are not used as authority or path input.

## Additional Bitbucket authentication source

Atlassian's [personal API-token guide](https://support.atlassian.com/bitbucket-cloud/docs/using-api-tokens/) says “Bitbucket also supports Bearer authentication” and shows `Authorization: Bearer {api_token}`, while the [REST authentication reference](https://developer.atlassian.com/cloud/bitbucket/rest/intro/#authentication-methods) says “To authenticate with an API token, use Basic HTTP Authentication,” with the Atlassian email and token. These official pages conflict. Because the personal API-token guide explicitly documents Bearer for an API token, it fits TaskPilot's current authentication halves; keep recommending repository access tokens with `repository:write` and `pullrequest:write`, whose scopes are listed by the REST reference.
