# WS5 - E2E, live test, CI, screenshots (agent: Claude Code)

Read `docs/orchestration/git-delivery/shared-rules.md` and `contract.md` (G9 above all) first; they are part of this brief. Then the reports of WS0 to WS4, ADR 0166 (test hosts) and
`docs/orchestration/done-sync-unassign/lead-notes.md` (how to start the stack and run the suite in groups). No ADR.

## You OWN

- `docker-compose.e2e-delivery.yml`, `web/e2e/**` except `logic.spec.ts`, `.github/workflows/ci.yml`, the opt-in live test, its part of `docs/dev/running-locally.md`,
  `docs/orchestration/git-delivery/screens/**`, `ws5-report.md`. A product defect: report it to the lead with evidence (mail, status), go on with the rest; do not fix it in `src/`.

## Work

1. `git-host` service: HTTPS, Git with receive-pack and Basic authentication, and the fakes of the three APIs, on names inside the compose network only. No published port except one on 127.0.0.1 for the
   tests to read and reset its state. A public image, nothing installed from an untrusted place, a certificate made at start and never committed. Its answers have the shape of the vendor documentation (ADR
   0167). Scenarios are set per repository by the tests: missing permission, failing pull request, moved branch, slow answer.
2. The override sets `Git__TestHosts`, the allow-list and short stale times. A test token that is plainly fake.
3. `api-delivery.spec.ts`, `delivery-ui.spec.ts`: every scenario of G9, skipped unless `E2E_DELIVERY=1`. Check the result on the Git server itself: one commit, right parent, right content and author, no
   other ref changed. After the whole run search the logs of api and worker, the database and the broker for the token: zero hits.
4. Both profiles: one delivery with a Full run.
5. Live test for Pablo (`TASKPILOT_GIT_LIVE_REPO`, `TASKPILOT_GIT_LIVE_TOKEN`), skipped without both; new branch with a unique name, prints the pull request URL, never touches another branch. Document how
   to run it for each host and how to clean up. **Do not run it.**
6. CI: a step after the Full specs that recreates api and worker with the delivery override and runs the two specs, if it adds less than about 5 minutes; measure it locally.
7. Order: the whole suite with push off first, then the delivery specs with the override. Leave the stack up without the override.
8. Screenshots 1440x900: the list at the end of G9.

Everything a test creates it also cleans up. No fixed sleeps where a poll works. Say what failed first and why.

## Facts at dispatch (lead)

- `feat/git-delivery` holds WS1 to WS4, all commands green. WS2 is fixing review findings in the adapters now (body text, run id search, Bitbucket paging by `next` with 50 per page, rate limit answers,
  address built from the link). Write the fakes to the vendor documentation, not to the current code. The lead tells you when the fixes are in `feat/git-delivery`: merge it then (local merge, no rebase)
  and run the delivery specs again.
- Compose project name: export `COMPOSE_PROJECT_NAME=git-delivery-ws5` for EVERY compose command, so that volumes are yours alone. Never touch volumes or containers of `taskpilot` or `feat-git-repositories-ws4`;
  the Ollama models in `taskpilot_taskpilot-ollama-data` must survive. No other stack is running, so the ports are free. At the end: `down -v` of your project (this replaces "leave the stack up" in 7).
- `.env` is not in the repository. Pass `POSTGRES_PASSWORD`, `Seed__DemoPassword` and the other required values as made-up shell values. Do not read or copy the `.env` of the main checkout.
- Test hosts: formats in ADR 0166. They use the user name `x-access-token`. The certificate authority file must be readable in Api and Worker. With test hosts set, api and worker run as Development.
- Run the suite in the three parallel groups of the lead notes, then `smoke` alone. Repeat a failed drag test alone before you call it a defect. Restore screenshots of older batches.
- Scope locators to the region "Agent run" or "Change proposal": the delivery line is in both.
- Nobody has tested yet, so it is yours: a successful delivery through the real broker; the consumer of `agent-deliveries` (redelivery, dead letters); a stop of the Worker during a push; the real writer inside
  the flow. Also test: a plan or title with `/approve`, `@name` and `fixes #1` arrives harmless at the fake; pushing switched off between the push and the pull request.
- Slow commands: independent parts in parallel, without overloading the machine. C: has 44 GB free: remove your images' build cache leftovers only if you made them.
