# WS5 report - E2E and screenshots

Agent: Claude Code. Branch `Pablovide/feat-ai-provider-ollama-ws5`. Never pushed.

## Summary

The AI provider API and admin tab have E2E coverage against the live stack with profile `ai` (`qwen2.5:0.5b`, CPU), the timeline chip
has logic cases, and the four screenshots are committed. Two full runs with the AI specs are green (199 passed, 4 skipped, 0 failed
each). Three product bugs were found; each is a `test.fixme`, and each fixme body was run once with the fixme removed and failed for
the reason below. No product code was changed.

## Findings (product bugs)

**F1 - the web proxy cuts TestAiProvider at 30 s (500).** The Api caps the test at 60 s (O8), but the Next rewrite proxy keeps its
default 30 s timeout. Measured with the endpoint set to a server on the Docker host that never answers:

| Route | Answer |
|---|---|
| through the web origin `:3000` | 500, plain text `Internal Server Error`, after 30015 ms |
| directly to the Api `:8080` | 200 `ok:false` with the unreachable message, after 60012 ms |

Impact: any provider answer slower than 30 s (cold or large model on CPU, hanging server) reaches the admin as a generic error, although
the tab says "A local model can take up to a minute to answer". A slow real model was not measured; the hanging server is the proof.
Likely fix (lead-only file): `experimental.proxyTimeout` above 60 000 ms in `web/next.config.ts`, for example `70_000`.
Fixme: `api-ai-provider.spec.ts`, "TestAiProvider through the web origin answers ok false when the provider hangs past 30 s".

**F2 - a successful save never shows its message.** "AI provider configured." / "AI provider updated." never appear (ADR 0101, WS4
"UI for WS5"). `useAiProviderMutations` writes the saved provider into the query cache, `AiProviderTab` renders
`<ProviderForm key={data.updatedAt}>`, the form remounts, and the `onSuccess` passed to `configure.mutate` is not called for the
unmounted component, so `status.show` never runs. The only feedback is the changed "Last saved" line. `test.reset()` in the same
callback does not run either (the remount resets that state anyway). Observed on the 200 path; the 201 path uses the same callback.
Error messages are not affected by this cause (a failed save changes no data); the E2E did not provoke a failed save in the UI.
Likely fix (`AiProviderTab.tsx`): stop remounting the form, or show the message from a callback that survives the remount.
Fixme: `admin-ai-provider.spec.ts`, "a successful save shows the success message".

**F3 - keyboard focus is lost after a save.** Same remount: the focused Save button is destroyed (the assertion reports it `inactive`).
A keyboard user has to Tab through the page again. Fix together with F2. Fixme: `admin-ai-provider.spec.ts`, "keyboard focus stays on
Save after a successful save". The passing keyboard test returns focus to the tab after saving.

Observations, not bugs: a stored API key cannot be cleared, so `hasApiKey` stays true after switching back to Ollama (documented in
admin.yaml); "Last saved ... by <user id>" shows a raw id (WS4 DECISION, left for review 1).

## Files

- `web/e2e/api-ai-provider.spec.ts`, `web/e2e/admin-ai-provider.spec.ts` (new)
- `web/e2e/logic.spec.ts` (additions), `web/e2e/support.ts` (additive: AI constants, throwaway admin, `deactivateUser`, `putAiProvider`)
- `docs/orchestration/ai-provider-ollama/screens/ai-provider-{empty,saved,test-ok,test-failed}.png` (1440x900)
- `docs/adr/0102-ai-provider-e2e-strategy.md`, this report

The screenshots are from the second full run. Its stack was already configured, so `ai-provider-empty.png` is the real page with its
GET answered by an intercepted 404. `ai-provider-saved.png` shows no success message because of F2.

## Decisions implemented

O13 (API E2E, UI E2E, screenshots, logic cases; CI is the lead's, C14), C8 (messages asserted literally), C15 (selectors of WS4), C18
(ADR 0102).

## Tests added

33 test cases (170 before, 203 now).

- `api-ai-provider.spec.ts` (12): 404 before configuring (also TestAiProvider 404); member 403 on all three, nothing written;
  anonymous 401; configure 201 with `Location` then 200, exact property set, no `apiKey`; domain 400s; test ok with model and latency;
  wrong model; closed port and unroutable address under 15 s without echoing the address; Commercial not supported yet with the key
  never echoed; 429 with `Retry-After` after 5; restore; fixme F1.
- `admin-ai-provider.spec.ts` (6): empty state, save, test ok; wrong model message; client validation sends nothing; keyboard-only
  form and test; fixmes F2 and F3.
- `logic.spec.ts` (15): the `describeActivityChip` / `formatEstimatedCost` cases of WS4. WS4's endpoint validator cases are not in
  `logic.spec.ts` (`isValidEndpoint` lives in a component; the brief asks for the chip cases); the UI validation test covers one
  invalid scheme.

Clean-stack evidence: the first run of `api-ai-provider.spec.ts`, alone, on the lead's clean stack: 11/11 passed (the F1 fixme was
added afterwards), 9.1 s, with the real 404 `Agents.ProviderNotConfigured`, first PUT 201 and `hasApiKey: false`. No seeded config
existed (`Seed__AiProvider` empty). The singleton cannot be deleted, so the 404 test skips in every later run; the UI spec never saw
the clean state, and its 201 branch has not run.

## How to run

From `web/`, stack already up, `E2E_MEMBER_PASSWORD` = `Seed__DemoPassword` of the repo `.env` (login and refresh limits raised).

| Stack | Command |
|---|---|
| with profile `ai` | `E2E_AI=1 npx playwright test` |
| only the AI specs | `E2E_AI=1 npx playwright test e2e/api-ai-provider.spec.ts e2e/admin-ai-provider.spec.ts` |
| without the profile | `npx playwright test` (AI specs skip) |

Optional: `E2E_OLLAMA_MODEL` (else `OLLAMA_TEST_MODEL`, else `qwen2.5:0.5b`), `E2E_OLLAMA_ENDPOINT` (`http://ollama:11434`),
`E2E_AI_TEST_PERMIT_LIMIT` (5), `E2E_HOST_FROM_API` / `E2E_HANG_BIND` (F1 fixme only), `SCREENSHOT_DIR`. A full run rewrites the
screenshots of earlier tasks: `git restore docs/orchestration/<task>/screens`.

## Verification

| Command / run | Result |
|---|---|
| Full suite 1, `E2E_AI=1` | exit 0: 199 passed, 4 skipped, 0 failed, 1.4 min |
| Full suite 2, `E2E_AI=1` | exit 0: 199 passed, 4 skipped, 0 failed, 1.4 min |
| Full suite, `E2E_AI` unset (Ollama still running) | exit 0: 185 passed, 18 skipped, 0 failed, 1.3 min |
| `npm run lint`, `npm run typecheck`, `npm run build` | pass |
| Raw colour / arbitrary value grep (new specs, added lines of the edited ones) | 0 hits |
| `dotnet build TaskPilot.slnx -c Release` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | exit 0 |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1501 passed; Api.Tests 376 passed, 9 skipped (LiveOllama), 0 failed |
| Stack without the `ai` profile | NOT RUN: the lead owns the stack. Only the skip path was checked (`E2E_AI` unset) |

The 4 skips with `E2E_AI=1`: fixmes F1, F2, F3 and the clean-stack 404 test.

**AI spec run time (CPU inference):** about 10 s of the 1.4 min, of which 5 s is the connect timeout on the unroutable address. The
first connection test on the fresh stack took 1.7 s (`latencyMs` 1678); later ones 102-133 ms. Unreachable: closed port 2-12 ms,
unroutable address 4998-5000 ms. These numbers say nothing about larger models or a cold CI download.

Only the live stack proves, now covered: EF save and read of the singleton (201 and 200 paths), the real Ollama adapter behind
TestAiProvider (ok, model not available, unreachable, connect timeout), the limiter and `Retry-After` through the proxy. Still not
proven: delivery of `AiProviderConfigChanged` by itself (the client cache key includes endpoint and model, so changed configs work
either way), the lost-race retry and 409, a real provider 429, and context-too-large.

## DECISION items

- **AI specs are opt-in with `E2E_AI=1`.** With it, an unreachable Ollama fails. Rejected: skipping when a TestAiProvider probe fails
  (writes the singleton, spends the limiter, can turn a broken AI job green).
- **Throwaway administrators** (deactivated after the run) for every spec that spends a limiter window; the Commercial case makes one
  call as the seeded admin. Rejected: sharing the seeded admin and waiting 60 s.
- **429 with the Commercial configuration:** no network call, so all calls fall in one window.
- **Clean-stack facts are conditional:** 201 or 200 and `hasApiKey` follow the state read first; the API 404 test skips when
  configured. Rejected: deleting the row with SQL.
- **UI empty state on a configured stack** comes from an intercepted GET 404.
- **Unreachable bound 15 s** (3 x the 5 s connect timeout, one attempt); `10.255.255.1` added because a closed port never exercises
  the connect timeout.
- **Passing UI tests do not wait for the success message** (F2); they wait for the PUT, the refetch, "Last saved" and the stored value.
- **F1 fixme uses a never-answering server on the Docker host**, the only way found to hold the answer past 30 s without touching
  Docker resources.

## Requests for changes outside owned files

- Lead, F1: `web/next.config.ts`, inside `experimental`: `proxyTimeout: 70_000,` then rebuild web and remove the `.fixme`. The test
  then takes about 60 s. On a Linux runner it also needs `extra_hosts: ["host.docker.internal:host-gateway"]` on the `api` service
  and `E2E_HANG_BIND=0.0.0.0`.
- Lead (or review fix), F2/F3: `web/src/components/admin/AiProviderTab.tsx`, then remove both `.fixme`.
- Lead, C14: apply WS3's `e2e-ai` job with one addition, without which both AI specs only skip and the job is green:

```yaml
      - name: Run AI end-to-end tests
        working-directory: web
        env:
          BASE_URL: http://localhost:3000
          E2E_MEMBER_PASSWORD: ChangeMe_Demo!Passw0rd
          E2E_AI: "1"
        run: npx playwright test e2e/api-ai-provider.spec.ts e2e/admin-ai-provider.spec.ts
```

  The job was not run here. On its clean database the UI spec runs first (file order), so it takes the real empty state and 201 path
  and the API 404 test skips.
- Lead: add ADR 0102 to `docs/adr/README.md`.

## Git

Branch `Pablovide/feat-ai-provider-ollama-ws5`; commits `5e15d2c` (AI specs and helpers), `bb96e7a` (chip logic cases), `42d27ef`
(ADR 0102 and screenshots), plus the report commit that follows this file. Stack state left behind: provider Ollama `qwen2.5:0.5b` at
`http://ollama:11434` (restored by the last test), with a stored fake Commercial key; deactivated E2E administrators and the usual E2E data.
