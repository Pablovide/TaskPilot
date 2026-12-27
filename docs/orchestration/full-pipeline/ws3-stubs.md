# WS3 - Stubs and compose override (agent: Codex, or Claude Code if Codex cannot run)

Read `docs/orchestration/full-pipeline/shared-rules.md` and `contract.md` first; both are part of this brief. Then ADR 0144 and 0153, and the README of both stubs. No ADR of your own.

## You OWN

- `web/e2e/fixtures/llm-stub/**`, `web/e2e/fixtures/fake-claude/**`, `docker-compose.e2e-full.yml` (new), `ws3-report.md`.

## Work

1. Both stubs detect `architect` (schema property `designNotes`) and `tester` (`testSummary`), as C12 says. Read the output shapes in
   `src/TaskPilot.Domain.Contracts/Agents/Llm/{ArchitectOutput,TesterOutput}.cs` and `Schemas/`.
2. Scenarios `pipeline-full-pass`, `pipeline-full-design`, `pipeline-full-test-bounce`, `pipeline-full-test-loop`. The edits must be valid
   against the same public repository file the existing pipeline scenarios edit. In `pipeline-full-design` the second design notes differ
   from the first; after a bounce the implementer's edit differs from the rejected one. The tester's text never says that something ran,
   except in one scenario of the node tests that you may add to prove the product's static line (not required).
   A scenario must survive a Worker restart: derive the bounce count from the prompt, not from memory. In the prompt the feedback
   sections are `review-feedback` (review bounce) and `test-feedback` (test bounce); `pipeline-full-test-loop` always bounces.
   The reviewer that follows a tester bounce also receives `test-feedback` and must pass; the tester itself receives no feedback
   section, so find a prompt-only way to see that the change was reworked (for example the reworked edit's text in `diff`).
3. Existing markers used in a Full run (`pipeline-pass`, `pipeline-slow` and the others) also get sensible architect and tester answers.
   All existing scenarios answer byte for byte as before in a Minimal run.
4. `docker-compose.e2e-full.yml`: only `Agents__Pipeline__Profile: Full` on `api` and `worker`. Check with
   `docker compose -f docker-compose.yml -f docker-compose.e2e.yml -f docker-compose.e2e-full.yml config` (set `POSTGRES_PASSWORD=x`; start nothing).

## Tests (node, both stubs; named in the report)

Per stub: stage detection of architect and tester (tester before reviewer), the four scenarios including the call after each bounce,
existing scenarios unchanged. Run `node --test` on both test files. Also `npm run lint` and `npm run typecheck` in `web/`.
