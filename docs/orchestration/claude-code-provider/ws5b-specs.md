# WS5b - E2E specs for the Claude Code CLI provider (agent: Claude Code)

Read `shared-rules.md`, `contract.md` (C10 API E2E and UI E2E bullets), the reports `ws2-report.md`, `ws4-report.md` (form
labels) and `ws5a-report.md` (fake CLI scenarios: `cc-*` markers are also read from `--model`), `web/e2e/support.ts`, and the
existing `admin-ai-provider.spec.ts`, `api-ai-provider.spec.ts`, `api-analyst.spec.ts`, `api-pipeline.spec.ts`. Branch from
`feat/claude-code-provider` (integrated). Report: `ws5b-report.md`.

The e2e stack is RUNNING (lead): `docker compose -f docker-compose.yml -f docker-compose.e2e.yml up -d` from the main checkout,
with the fake CLI mounted into api and worker. Do NOT start, stop, rebuild or `down` it. Run Playwright from your worktree's
`web/` against it (`export Seed__DemoPassword="$(grep '^Seed__DemoPassword=' <main checkout>/.env | cut -d= -f2-)"`; the main
checkout is `E:/Projects/UNIVERSITY/TaskPilot`). The installation has ONE provider config shared by every spec: each spec that
changes it must restore the previous config (Ollama endpoint of the stub) in `afterAll`/`finally`, and run serially
(`test.describe.configure({ mode: "serial" })`), so the rest of the suite keeps working.

## Owns

- `web/e2e/api-ai-claude-code.spec.ts`: `configure claude code cli returns 200 and get hides the credential`,
  `get shows credential kind and has api key`, `test connection is ok with the fake cli and names the cli version`,
  `test connection with an auth error returns ok false and the auth message` (model `[stub:cc-auth]`),
  `test connection with a budget error returns the budget message` (model `[stub:cc-budget]`),
  `configure with an endpoint returns 400 endpoint not allowed`, `configure without credential kind returns 400`,
  `switch back to ollama works`, `analyst ask2 then ready runs on the fake cli with model tokens and cost in the activity`,
  `pipeline pass runs end to end on the fake cli with model tokens and cost in the activity`,
  `member gets 403 on get configure and test`.
- `web/e2e/admin-ai-claude-code.spec.ts`: `configure claude code through the form`, `credential field shows the stored state
  and never the secret`, `test connection shows ok with the cli version`, `test connection shows the auth failure`,
  `endpoint is hidden for claude code`, `keyboard walk of the claude code form`; screenshots 1440x900 to
  `docs/orchestration/claude-code-provider/screens/`: `form-empty.png`, `form-saved.png`, `test-ok.png`, `test-failed.png`.
- `web/e2e/support.ts` helpers you need (additive only).
- No ADR (0153 covers the strategy); DECISION lines in the report.

## Checks

Your two specs green; then the whole suite once (`npx playwright test`) to prove the provider is restored; record counts and
any flake (rerun once). Any product defect: describe it with evidence in the report (do not fix product code; the lead does).
Use only fake credentials such as `sk-ant-fake-...` / `fake-oauth-token`; never the real `TASKPILOT_CLAUDE_CODE_TOKEN`.
