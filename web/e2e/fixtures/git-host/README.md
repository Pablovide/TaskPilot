# Simulated Git host

Test-only server of `docker-compose.e2e-delivery.yml` (git delivery G9, ADR 0166). It needs Node, `git` with `http-backend` and
`openssl`, which the public image `node:22-bookworm` has; nothing is installed.

- **HTTPS (443, inside the compose network only).** Git with receive-pack and Basic authentication (`x-access-token` and the fake
  token of `GIT_HOST_TOKEN`) on `github.e2e.test`, `gitlab.e2e.test`, `bitbucket.e2e.test` and `plain.e2e.test`, and the pull request
  APIs (`apis.mjs`) on `api.github.e2e.test`, `gitlab.e2e.test/api/v4` and `api.bitbucket.e2e.test/2.0`. `plain` has no API.
- **Certificate.** A new authority at every start. Only its certificate leaves the container, in the volume `git-host-ca`, which api
  and worker mount read-only. They read it once, so recreate them after `git-host` was recreated or restarted.
- **Control (8080, published on 127.0.0.1:8099, `E2E_GIT_HOST_PORT`).** `POST /repositories` makes a repository (`branches`, and `head` for
  the default branch that the host names); the other calls take
  `?repository=<host>/<owner>/<name>`:

| Call | Does |
| --- | --- |
| `GET /repository` | refs, pull requests, comments, every request (never the token) and what is held |
| `PATCH /repository` | `permissions` (`token`, `write`, `pullRequests`), `apiFailure` (`method`, `status`, `headers`, `body`, `times`), `hold`, `moveBeforePush` |
| `POST /release` | lets held requests go on |
| `GET /commit?revision=` | parents, author, message and changed files with their content |
| `GET /log?revision=` | all commits of a revision and the answer of `git fsck --strict` |
| `POST /commits`, `POST /pull-requests` | what somebody else does on the host |
| `DELETE /repository` | removes it |

`hold` stops at `push` (before Git gets the commit), `push-answer` (the commit is there, the client does not know), `push-advertisement`,
`fetch-advertisement`, `fetch` or `api`. A client that goes away while it is held has done nothing, except at `push-answer`.

The APIs follow the vendors' documentation (links in ADR 0167), not TaskPilot's adapters: status codes, error bodies, page sizes, the
`next` of Bitbucket, newest-first notes on GitLab. For an existing pull request Bitbucket documents no answer; the fake says 400.
