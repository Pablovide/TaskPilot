# ADR 0167: Pull request adapters and content rules

Status: Accepted

## Context

Agent delivery needs a pull request on GitHub, GitLab, or Bitbucket Cloud. The linked repository URL selects the host; API calls use fixed HTTPS API origins and the shared `IGitHostConnections` handler, with redirects disabled and a 1 MiB response cap. Explicitly configured Git test hosts select a fake API base and vendor through `FindTestApi`; all other hosts use their adapter's fixed API origin. The token is decrypted only for the API call and is sent only in the authorization header to that API origin. The application does not merge, approve, close, assign reviewers, label, or edit an existing pull request.

## Decision

The adapters search only open requests with the exact source and target branches, same-repository source, and correct host state. They reuse one and add a run comment once; the run id in the body and comments makes retries idempotent. A create conflict triggers one final search. Each listing stops after ten pages of 100 results.

The fixed body includes task link when configured, plan, optional design notes, the proposal validation text, model, token counts, reported cost, and the review sentence. User and model text loses control characters, is capped at 8,000 characters per section and 30,000 overall, and has mentions, issue-closing syntax, issue URLs, HTML, and image or hiding Markdown neutralized while keeping the words readable. The run id is a fixed final marker.

Returned URLs are accepted only when they use HTTPS, the repository host, and the repository's own documented URL path. A foreign or malformed URL is discarded and reported as PullRequestUnavailable. The error mapping is 401/403 permission denied; 404 repository not found; 409/422 rejected; 429 rate limited; 5xx unavailable; other 4xx rejected. Retry-After seconds or date is waited only when it fits in the 60-second pull request attempt; otherwise RateLimited is returned.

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

Use a repository access token with `repository:write` and `pullrequest:write` (and read access implicit in write). The Bitbucket REST authentication reference lists those repository access token scopes. Atlassian's [personal API-token guide](https://support.atlassian.com/bitbucket-cloud/docs/using-api-tokens/) says “Bitbucket also supports Bearer authentication” and gives `Authorization: Bearer {api_token}`; it also gives Basic using the account email and token. That guide documents `x-token-auth` for Git commands, so a personal API token can satisfy both authentication halves TaskPilot currently uses. The [Bitbucket REST authentication reference](https://developer.atlassian.com/cloud/bitbucket/rest/intro/#authentication-methods) separately says “use Basic HTTP Authentication” with the Atlassian email as username and token as password. These official pages conflict on REST bearer support; TaskPilot keeps one REST scheme, Bearer, which is explicitly documented by the personal API-token guide, and recommends the repository access token because its required scopes are directly documented in the REST reference. The personal token scopes use endpoint-specific names such as `read:repository:bitbucket` and `write:repository:bitbucket`, not the repository access-token scope spelling. Bitbucket can return 429 and rate-limit headers; `Retry-After` is honored when present and fitting the attempt.

## Consequences

Unknown allow-listed Git hosts are push-only unless they are an explicitly configured test host with a matching fake API entry. Lists are bounded to 1,000 records. If a matching open pull request cannot be identified within that bound, the adapter may create a duplicate; this fixed resource limit is preferable to an unbounded API attempt. The host response is never trusted to choose a returned URL.

## Decisions

- DECISION: use a 60-second pull request attempt budget, matching the fixed delay boundary used by the adapter. A domain-supplied remaining timeout is not in the port; a separate per-attempt timer would be a contract change. Retry-After over the remaining 60 seconds yields RateLimited.
- DECISION: GitHub's fork identity is checked by matching source and target repository full names. Bitbucket source is repository-local by endpoint. GitLab checks source and target project ids.
- DECISION: unsupported repository path forms are rejected before creating an HTTP request.

## Additional Bitbucket authentication source

Atlassian's [personal API-token guide](https://support.atlassian.com/bitbucket-cloud/docs/using-api-tokens/) says “Alternatively, they can be sent in a HTTP Authorization header” for Basic credentials, then “Bitbucket also supports Bearer authentication” with `Authorization: Bearer {api_token}` and documents `x-token-auth` for Git. The [REST authentication reference](https://developer.atlassian.com/cloud/bitbucket/rest/intro/#authentication-methods) says “use Basic HTTP Authentication” with the Atlassian email and API token. Since the personal API-token guide explicitly documents Bearer, a personal API token fits both current TaskPilot authentication halves, although the two official pages conflict. Keep recommending repository access tokens with `repository:write` and `pullrequest:write`, as their scope names are listed by the REST reference.
