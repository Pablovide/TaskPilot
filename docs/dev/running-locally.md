# Running TaskPilot locally

## Docker Compose

Prerequisites: Docker Desktop with its daemon running, Compose v2, and a host with ports 3000, 8080, 5432, 5672 and 15672 available.

From the repository root, copy the development environment and start the complete stack:

```bash
cp .env.example .env
docker compose up --build
```

The first API start creates the administrator from `Admin__Email` and `Admin__Password`. The sample `.env` values are development-only. Demo data is loaded when `Seed__DemoData=true`.

### Optional local AI provider

Ollama is optional and stays out of the default stack. Copy `.env.example` as above, then start the full stack with its AI profile:

```bash
docker compose --profile ai up --build
```

Compose starts Ollama on `127.0.0.1:11434` and the one-shot `ollama-pull` service downloads `OLLAMA_MODEL` (default `qwen2.5:3b`) before exiting. The first pull depends on your connection and commonly takes several minutes; plan for roughly 2 GB of model storage for `qwen2.5:3b` and 0.4 GB for `qwen2.5:0.5b` (397 MB in the local check below). CPU inference is the default and needs several GB of available RAM; larger models need proportionally more. The CI/E2E model is `OLLAMA_TEST_MODEL=qwen2.5:0.5b` to keep downloads smaller. These are approximate model-file/disk and runtime-memory expectations.

For NVIDIA GPU acceleration, merge the optional override into the command:

```bash
docker compose -f docker-compose.yml -f docker-compose.gpu.yml --profile ai up --build
```

To pull a different model for one run, set `OLLAMA_MODEL` for `ollama-pull` (for example `OLLAMA_MODEL=llama3.2:1b docker compose --profile ai run --rm ollama-pull`), or pull it from the running service with `docker compose exec ollama ollama pull llama3.2:1b`. Configure the provider in the administrator UI with endpoint `http://ollama:11434` and the model name, or set `Seed__AiProvider=ollama` to let enabled demo seeding create the initial config using `OLLAMA_MODEL`. An empty `Seed__AiProvider` disables this seed path.

The model files live in `taskpilot_taskpilot-ollama-data`. To wipe only Ollama models, remove the stopped Ollama containers and then remove the volume with `docker compose --profile ai rm -sf ollama ollama-pull` followed by `docker volume rm taskpilot_taskpilot-ollama-data`; the next AI-profile startup will pull the configured model again. Compose creates the volume on first use; `docker compose --profile ai down -v` removes it too, while a plain `docker compose down -v` (no profile) keeps the downloaded models.

Model prices for the cost estimate (R12) are a list, because model names contain `:`: `Ai__Pricing__Models__0__Model=<name>`, `Ai__Pricing__Models__0__InputPerMTokUsd=<usd>`, `Ai__Pricing__Models__0__OutputPerMTokUsd=<usd>`; Ollama models always cost 0. After rotating `Secrets__EncryptionKey` / `Secrets__KeyId`, keep the old key readable with `Secrets__RetiredKeys__<old key id>=<old base64 key>`.

Compose passes variables to the containers one by one, so these open-ended keys (prices, retired keys, `RateLimiting__AiProviderTest__WindowSeconds`) are **not** read from `.env` (review 1, R1-05). Put them in a local `docker-compose.override.yml` (Compose loads it automatically; do not commit it), for both services:

```yaml
services:
  api:
    environment: &ai-extra
      Ai__Pricing__Models__0__Model: example-commercial-model
      Ai__Pricing__Models__0__InputPerMTokUsd: "3.00"
      Ai__Pricing__Models__0__OutputPerMTokUsd: "15.00"
      Secrets__RetiredKeys__dev-0: <old base64 key>
  worker:
    environment: *ai-extra
```

If Ollama is stopped or unreachable, the API and worker continue running. `TestAiProvider` reports the connection failure; application startup does not depend on Ollama.

The agent pipeline (tasks 3.7/3.8: hand a ToDo or Doing task to the AI Agent) needs a configured provider and a project repository that has synced successfully; it produces a downloadable patch, and pushes it only when the repository link allows agents to push (see *Git repositories*). Its settings are `Agents__Pipeline__*` and `Agents__Memory__Share` (commented in `.env.example` with their defaults; compose passes them to the Worker, and `Agents__Pipeline__Profile` to the API too).

#### Pipeline profile: Minimal or Full

`Agents__Pipeline__Profile` chooses the stages of **new** runs ([ADR 0162](../adr/0162-full-pipeline-profile-by-configuration.md)): `Minimal` (default) runs planner, implementer and reviewer; `Full` runs planner, architect, implementer, reviewer and tester. To enable Full, set it in `.env` and recreate both services:

```sh
# .env
Agents__Pipeline__Profile=Full
Agents__RunTimeoutSeconds=1500
```

```sh
docker compose up -d api worker
```

- **Same value for the API and the Worker.** The API copies the profile into each run it queues. A run keeps that profile: runs queued before the change finish with their own stages.
- **The tester runs nothing.** It is a static validation by the model; no test, build or command is executed, and the proposal says so in its first line.
- **Cost.** Full makes at least five model calls instead of three, and every bounce adds two or three more (at most 20 stages per run).
- **Tokens per run.** Raise the maximum tokens per run in Admin, AI provider. Five stages share the budget, so each one gets a smaller part; 1.5 times the Minimal value gives every stage of the first pass at least the part it has in Minimal. A budget that is too small ends the run with "The run would exceed its token budget."
- **Time.** `Agents__RunTimeoutSeconds` stays 900 by default. On a CPU-only Ollama use 1500 for Full. Never go above 1700: the broker closes a message that is not acknowledged after 30 minutes.
- **Output limits of the new stages.** `Agents__Pipeline__ArchitectMaxOutputTokens` (1500) and `Agents__Pipeline__TesterMaxOutputTokens` (1024). Both calls use the request timeout of the provider.

Post-3.8 keys: `Agents__Analyst__MaxRounds` (default 3) now caps only the automatic re-evaluation chain; `Agents__Analyst__MaxManualRounds` (default 10, at least `MaxRounds`) caps the total rounds of a task, including manual "Run analyst again" retries (API and Worker, keep them equal). `Agents__Pipeline__WholeFileMaxBytes` (default 8192) is the largest existing file the implementer may rewrite whole (`replaceFile` edits); `Agents__Pipeline__ImplementerTimeoutSeconds` (default 600) is the per-call timeout of the implementer, sized for CPU inference; a timeout ends the run with "The AI provider did not answer in time." instead of an invalid-output error (Worker).

### Claude Code (CLI) provider

This provider runs the Claude Code CLI inside the `api` (Test connection) and `worker` (agent runs) containers; both images ship it at a pinned version ([ADR 0151](../adr/0151-claude-code-cli-in-the-images.md)). It needs outbound HTTPS to Anthropic, no Compose profile and no Ollama. How it is isolated: [ai-claude-code-cli.md](../architecture/ai-claude-code-cli.md).

Get **one** credential:

- **Subscription token** (Claude subscription): on a machine with Claude Code installed, run `claude setup-token`, sign in and copy the token it prints.
- **Console API key** (pay per use): create a key in the Anthropic Console (https://console.anthropic.com).

**Set `Secrets__EncryptionKey` in `.env` first.** The credential is stored encrypted by the api and decrypted by the worker, so both must use the same key. Without it each service makes its own ephemeral key (Development only) and every agent run in the worker fails with "The AI provider rejected the credential." (the worker logs "could not be decrypted") although Test connection in the api passes. Generate one as described under *Secrets* below. The E2E override sets a fixed test-only key for both services.

Configure it: sign in as administrator, open Admin, **AI provider**, and choose **Claude Code (CLI)**. Enter the model (`sonnet`, `opus`, `haiku` or a full model name), pick the credential type, paste the credential, and optionally set **Max USD per call** and the maximum tokens per run. There is no endpoint. Save, then **Test connection**. The credential is stored encrypted and never shown again; leaving the field empty on a later save keeps the stored one. It cannot be seeded and does not belong in `.env`.

To switch back to Ollama, choose **Ollama** in the same tab, set the endpoint `http://ollama:11434` and the model, save, and make sure the stack runs with `--profile ai`.

- **Costs and limits.** Calls count against your subscription limits or are billed to your Console account. The cost on the task timeline is the CLI's own estimate; with a subscription token it is not an invoice. **Max USD per call** caps one call, not a run; the run is bounded by its token budget. The CLI has no temperature or maximum-output setting.
- **Privacy.** While this provider is active, task text, comments and repository context are sent to Anthropic. Use Ollama when that content must stay on your machine.
- **Settings.** `Ai__ClaudeCode__*` (listed with their defaults in `.env.example`). To build the images with another CLI version: `docker compose build --build-arg CLAUDE_CODE_VERSION=<version> api worker`.
- **Without Docker.** Install Claude Code on the host, make `claude` reachable on `PATH` (or set `Ai__ClaudeCode__ExecutablePath`) and set `Ai__ClaudeCode__WorkRoot` to a writable folder.

Live tests call the real service and cost money, so they are skipped unless a credential is in the environment. `TASKPILOT_CLAUDE_CODE_TOKEN` holds the credential and `TASKPILOT_CLAUDE_CODE_CREDENTIAL` says what it is: `oauth` (default) or `apikey`. Set them in your shell only, never in a file of the repository. The tests need a `claude` executable on the host and use the model `haiku`:

```bash
cd src
dotnet test TaskPilot.slnx -c Release --filter Category=LiveClaudeCode
```

The live smoke drives the running application instead: the analyst on three sample tasks and one pipeline hand-over on octocat/Spoon-Knife, model `sonnet`. Start the stack **without** `docker-compose.e2e.yml` (that override replaces the CLI with a fake; the smoke skips if it sees it), with `Secrets__EncryptionKey` set and the provider either unconfigured or Ollama. Export `TASKPILOT_CLAUDE_CODE_TOKEN` as above, then:

```bash
cd web
E2E_CLAUDE_CODE_LIVE=1 E2E_MEMBER_PASSWORD="<Seed__DemoPassword from .env>" npx playwright test e2e/claude-code-live.spec.ts
```
If the run is killed before its cleanup, the real credential stays stored: open Admin, AI provider, and enter a dummy credential
or switch the provider back to Ollama after saving a dummy for Claude Code.

It prints one JSON line per run (outcome, questions and score or stages and loops, diff, tokens, latency, reported cost, retries, escalation reason). The model's verdicts never fail it. Afterwards it puts the Ollama configuration back and replaces the stored credential with a dummy.

| Service | URL |
| --- | --- |
| Web app | http://localhost:3000 |
| API | http://localhost:8080 |
| API health | http://localhost:8080/health |
| RabbitMQ management | http://localhost:15672 |
| PostgreSQL | localhost:5432 |

The PostgreSQL database and user are both `taskpilot`, with `POSTGRES_PASSWORD` from `.env`. RabbitMQ management credentials are `RABBITMQ_DEFAULT_USER` and `RABBITMQ_DEFAULT_PASS` from `.env`. Stop with `docker compose down`. To reset the database and broker, including the administrator and demo data, run `docker compose down -v` and start the stack again.

### Upgrading a checkout that used SQL Server

There is no data migration ([ADR 0157](../adr/0157-postgresql-instead-of-sql-server.md)): the new stack starts with an empty database. In `.env`, replace `MSSQL_SA_PASSWORD` with `POSTGRES_PASSWORD`, then start the stack as above. The old database volume is no longer part of the Compose file, so `docker compose down -v` does not remove it; delete it with `docker volume rm <compose-project>_taskpilot-sql-data`.

## Git repositories

In the project settings page, use **Link repository** and enter the HTTPS URL and default branch. A personal access token is
optional and is stored encrypted; it is never shown again. Linking queues a read-only sync. The Worker stores clones on the
named `repos` volume mounted at `/var/lib/taskpilot/repos` only in that service. The defaults are `Git__SyncTimeoutSeconds=300`
and `Git__MaxRepositorySizeMB=500`.

When **Allow agents to push** is enabled on the repository link, a successful agent run pushes its change to the working branch
and opens a pull request. The stored link token is used for both Git and the pull request API. The switch is unavailable without
a stored token. The repository's CI can run on a push before a reviewer has reviewed the change.

Create a token for the linked host and grant these permissions:

- **GitHub:** [create a fine-grained personal access token](https://docs.github.com/en/authentication/keeping-your-account-and-data-secure/managing-your-personal-access-tokens#creating-a-fine-grained-personal-access-token) for the repository. Grant **Contents: Read and write** and **Pull requests: Read and write**. GitHub's REST API uses `Authorization: Bearer <token>`.
- **GitLab:** [create a project or personal access token](https://docs.gitlab.com/user/profile/personal_access_tokens/) with `api` and `write_repository`. GitLab accepts the `PRIVATE-TOKEN` header for access tokens; the REST API also accepts `Authorization: Bearer <token>` for OAuth tokens. Agent push currently authenticates Git over HTTPS as `oauth2` and pull requests with the `PRIVATE-TOKEN` header.
- **Bitbucket Cloud:** [create a repository access token](https://support.atlassian.com/bitbucket-cloud/docs/repository-access-tokens/) with `repository:write` and `pullrequest:write`. TaskPilot sends the REST token as a Bearer token and uses the Git username `x-token-auth`. The Atlassian [personal API-token guide](https://support.atlassian.com/bitbucket-cloud/docs/using-api-tokens/) says “Bitbucket also supports Bearer authentication” and shows `Authorization: Bearer {api_token}`; it also shows Basic with account email and token, and Git's `x-token-auth`. The [REST authentication reference](https://developer.atlassian.com/cloud/bitbucket/rest/intro/#authentication-methods) says “To authenticate with an API token, use Basic HTTP Authentication,” with Atlassian email and API token. These official pages conflict on REST authentication for personal API tokens. Because the personal API-token guide explicitly documents Bearer for an API token, a personal API token fits TaskPilot's current authentication halves. Keep recommending repository access tokens because their `repository:write` and `pullrequest:write` scopes are listed by the REST reference; personal API tokens have endpoint-specific scope names.

The pull request adapter follows `Retry-After` only when the wait fits in its 60-second attempt window. Invalid credentials and insufficient permissions leave a fixed failure code on the delivery; vendor response text is not shown.

`Git__SyncTimeoutSeconds` accepts 1 to 1500; a larger value stops the API and the Worker at startup. The limit stays below
RabbitMQ's default consumer timeout (30 minutes), after which the broker closes the channel of an unacknowledged message. If a
broker is configured with a shorter `consumer_timeout`, keep the value well below it; the Worker subscribes again when its
channel is closed. The API and the Worker must use the same value: a sync still `Queued` or `Syncing` 120 seconds after it
counts as stale, and **Sync now** queues it again.

Only `github.com`, `gitlab.com`, and `bitbucket.org` are allowed by default. To permit another public Git host, add its exact
hostname to `Git__AllowedHosts` in `.env`, comma-separated (for example `Git__AllowedHosts=github.com,git.example.org`; a non-default port must be listed as `host:port`, for example `git.example.org:8443`), then
recreate the API and Worker with `docker compose up -d --force-recreate api worker`. The API and Worker must use the same list.
The runtime address filter still refuses loopback, private, link-local, and other non-public addresses even when the hostname is
allow-listed. This is intentional: allowing a hostname that resolves to localhost or a private address could let a project
link reach TaskPilot's own services or other internal systems. Self-hosted Git on localhost or private networks is therefore
refused by design.

`docker compose down` keeps repository clones. To wipe only clones, stop the stack and remove its `repos` volume (the name is
`<compose-project>_repos`; list it with `docker volume ls`):

```bash
docker compose down
docker volume rm <compose-project>_repos
```

The database link remains; the next sync will create the clone again. Avoid `docker compose down -v` when you want to preserve
the database, broker, attachments, or Ollama data.

### Live delivery test

One opt-in test pushes to a **real** repository and opens a real pull request there. It is skipped unless both variables are
set, and neither CI nor the normal test run sets them:

- `TASKPILOT_GIT_LIVE_REPO`: the HTTPS address, for example `https://github.com/<owner>/<repository>`. Use a repository made for
  this. Its CI can run on the push.
- `TASKPILOT_GIT_LIVE_TOKEN`: a token for that repository only, with the permissions of the list above. Set it in your shell,
  never in a file of the repository.
- `TASKPILOT_GIT_LIVE_DEFAULT_BRANCH` (optional): the branch the pull request goes to; `main` when unset. It must have a commit.

```bash
cd src
read -rs TASKPILOT_GIT_LIVE_TOKEN && export TASKPILOT_GIT_LIVE_TOKEN   # paste the token, then Enter: it stays out of the history
export TASKPILOT_GIT_LIVE_REPO=https://github.com/<owner>/<repository>
dotnet test TaskPilot.slnx -c Release --filter Category=LiveGitDelivery --logger "console;verbosity=detailed"
unset TASKPILOT_GIT_LIVE_TOKEN TASKPILOT_GIT_LIVE_REPO
```

Run it once per host: only the address and the token change (`https://gitlab.com/<group>/<project>`,
`https://bitbucket.org/<workspace>/<repository>`). It creates a branch `taskpilot-live/<date>-<random>` with one new file of the
same name, opens a pull request, asks for it a second time to check that no second one is opened (this can add a comment), and
prints the branch, the commit and the address of the pull request. It never writes to another branch and never merges.

It does not clean up, so that you can look at the result. Afterwards close the pull request without merging and delete the branch:

- **GitHub:** **Close pull request**, then **Delete branch** on the same page.
- **GitLab:** **Close merge request**, then delete the branch under **Code**, **Branches**.
- **Bitbucket:** **Decline**, then delete the branch under **Branches**.

If the test failed after the push there is only the branch to delete; its name is in the output. Revoke the token when you are done.

## Attachment files

Uploaded task attachments are stored as files, not in the database (ADR 0087). Under Compose they live on the named volume `attachments` (Docker names it `<project>_attachments`), mounted at `/var/lib/taskpilot/attachments` in the `api` service only; the path is the `Attachments__RootPath` setting. Files are stored as `{projectId}/{taskId}/{attachmentId}` with no file extension, and the original name is kept only in the database. The size limit is `Attachments__MaxSizeBytes` (default 10485760, 10 MiB).

- Keep the files: `docker compose down` leaves the volume alone.
- Wipe everything (database, broker, attachments): `docker compose down -v`.
- Wipe only the attachment files: `docker compose down`, then `docker volume rm <project>_attachments` (list with `docker volume ls`), then start again. Attachment rows in the database then point to missing files and download answers 404 `Tasks.AttachmentContentMissing`.

Without Docker, set `Attachments__RootPath` to any writable folder; when unset, the API uses a `taskpilot-attachments` folder under the system temp directory.

## Without Docker

Install .NET 10, Node.js 24, PostgreSQL 17 (built with ICU, as the official packages are), and RabbitMQ. Create the role and the database, then apply the scripts of `db/init` in order with `psql`:

```bash
createuser --pwprompt taskpilot
createdb --owner=taskpilot --template=template0 --locale-provider=icu --icu-locale=und taskpilot
for script in db/init/*.sql; do psql -v ON_ERROR_STOP=1 -h localhost -U taskpilot -d taskpilot -f "$script" || break; done
```

Set `ConnectionStrings__TaskPilot` (`Host=localhost;Port=5432;Database=taskpilot;Username=taskpilot;Password=<password>`) and `Messaging__RabbitMq__Host`, `Messaging__RabbitMq__Port`, `Messaging__RabbitMq__User`, and `Messaging__RabbitMq__Password` environment variables for both hosts. Configure `Jwt__Issuer`, `Jwt__Audience`, `Jwt__SigningKey`, `Admin__Email`, `Admin__Password`, and `Seed__DemoData` for the API.

Run each process in a separate terminal:

```bash
cd src
dotnet run --project TaskPilot.Api
dotnet run --project TaskPilot.Worker
```

```bash
cd web
npm ci
$env:API_INTERNAL_URL = "http://localhost:8080" # PowerShell; use export on bash. Read at `next build`/`next dev` start: the rewrite destination is frozen into the build, so the web image takes it as build arg `API_INTERNAL_URL` (compose sets http://api:8080)
npm run dev
```

## Troubleshooting

- Check readiness with `docker compose ps`; API and web wait for healthy dependencies, while API and Worker retry broker connections during startup.
- If a host port is occupied, stop the conflicting process before starting Compose.
- If bootstrap credentials need to change, edit `.env`; an existing database keeps the already created administrator. Use `docker compose down -v` to initialize a fresh database.
- For schema startup failures, inspect `docker compose logs db-init postgres`.
- `POSTGRES_PASSWORD` is applied only when the database volume is created. If you change it later, the API, the Worker and `db-init` fail with `password authentication failed`; restore the old value or reset with `docker compose down -v`.
- If the API or Worker exits at startup with `Secrets:EncryptionKey is required outside Development` (or refuses the example key), your
  `.env` predates the AI provider (task 3.5a). Generate a key with `openssl rand -base64 32` (PowerShell:
  `[Convert]::ToBase64String([Security.Cryptography.RandomNumberGenerator]::GetBytes(32))`) and set it as `Secrets__EncryptionKey`,
  with `Secrets__KeyId` (copy the other new keys from `.env.example`). The `.env.example` value is public and only for a local
  Development stack; outside Development it is refused. Api and worker must share the key: in Development without a key each process
  makes its own ephemeral one and logs a warning, so a value one protects cannot be read by the other.
- OpenAPI/Swagger is available at http://localhost:8080/swagger in Development.

## Live database tests

The tests with the trait `LiveSql` run against a real PostgreSQL and are skipped unless `TASKPILOT_PG_TEST` holds a connection string ([ADR 0156](../adr/0156-postgresql-tests-and-live-sql-verification.md)). Each test creates a database with a random name and drops it afterwards, so the role must be allowed to create databases; the `taskpilot` role of the Compose stack is. Your own data is not touched.

```bash
cd src
TASKPILOT_PG_TEST="Host=127.0.0.1;Port=5432;Database=taskpilot;Username=taskpilot;Password=<POSTGRES_PASSWORD from .env>" \
  dotnet test TaskPilot.slnx -c Release --filter Category=LiveSql
```

## End-to-end tests (Playwright)

The Playwright suite (`web/e2e`) runs against a running stack and does not start one. From the repository root:

```bash
# Raise the login and session-refresh rate limits for this stack only (defaults 10 and 60 per minute per IP; .env.example keeps them).
RateLimiting__Login__PermitLimit=200 RateLimiting__Refresh__PermitLimit=600 docker compose up --build -d --wait
# PowerShell: $env:RateLimiting__Login__PermitLimit = "200"; $env:RateLimiting__Refresh__PermitLimit = "600"
cd web
npm ci && npx playwright install chromium
E2E_MEMBER_PASSWORD="<Seed__DemoPassword from .env>" npx playwright test
```

- `E2E_MEMBER_PASSWORD` (or `Seed__DemoPassword` in the environment) is the password of the seeded members; `E2E_ADMIN_EMAIL` and `E2E_ADMIN_PASSWORD` override the administrator defaults of `.env.example`.
- A Playwright global setup (`web/e2e/global-setup.ts`) logs in once per seeded user and shares the access tokens with the API specs through `web/e2e/.auth/` (git-ignored). The suite also works without the override: logins wait on `429` (`Retry-After`) and retry, it is only slower (about 2 minutes extra with the default limit).
- Screenshots of the admin screens are written to `docs/orchestration/users-rbac/screens/` (`SCREENSHOT_DIR` overrides).
- The specs create their own users, teams and projects with unique names and never change the seeded accounts. There is no delete operation, so test data accumulates until `docker compose down -v`.
- Live pipeline smoke (opt-in, tasks 3.7/3.8): with the stack started with `--profile ai`, run `E2E_PIPELINE_LIVE=1 OLLAMA_MODEL=qwen2.5:3b npx playwright test e2e/pipeline-live.spec.ts`. It hands one small README task (octocat/Hello-World, needs outbound HTTPS) to the agent with the real model and writes its observations to `web/test-results/pipeline-live.json`; only infrastructure failures fail it. `E2E_ANALYST_LIVE=1` does the same for the analyst (`analyst-live.spec.ts`).
- The repository specs (`api-repository.spec.ts`, `project-settings.spec.ts`) link https://github.com/octocat/Hello-World and need outbound HTTPS to github.com from the worker. The address-filter cases are opt-in: `docker compose -f docker-compose.yml -f docker-compose.e2e-git.yml up -d --wait api worker`, run with `E2E_GIT_FILTER=1`, then restore the default allow-list with `docker compose -f docker-compose.yml up -d --wait api worker`. Their screenshots go to `docs/orchestration/git-repositories/screens/`.
- **Git delivery** (`api-delivery.spec.ts`, `delivery-ui.spec.ts`, opt-in): agents push to a simulated Git host that also imitates the pull request APIs, so nothing leaves the machine ([README](../../web/e2e/fixtures/git-host/README.md)). The specs skip without `E2E_DELIVERY=1`. They stop, kill and start the Worker and read the database and the broker through `docker compose`, so run them alone and from the machine of the stack. Run the rest of the suite first, then recreate the API and the Worker with the override:

  ```bash
  F="-f docker-compose.yml -f docker-compose.e2e.yml -f docker-compose.e2e-delivery.yml"
  RateLimiting__Login__PermitLimit=200 RateLimiting__Refresh__PermitLimit=600 docker compose $F up -d --wait git-host
  RateLimiting__Login__PermitLimit=200 RateLimiting__Refresh__PermitLimit=600 docker compose $F up -d --no-deps --force-recreate --wait api worker
  cd web
  E2E_DELIVERY=1 E2E_MEMBER_PASSWORD="<Seed__DemoPassword from .env>" npx playwright test e2e/api-delivery.spec.ts e2e/delivery-ui.spec.ts
  ```

  Add `-f docker-compose.e2e-full.yml` and `E2E_PIPELINE_FULL=1` for deliveries of Full runs. The Git host makes a new certificate authority at every start, so recreate the API and the Worker after it. Their screenshots go to `docs/orchestration/git-delivery/screens/`. Remove the volume of the certificate with `docker compose $F down -v`, which also removes the data of the stack.
