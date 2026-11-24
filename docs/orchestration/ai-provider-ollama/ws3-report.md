# WS3 report - Compose, Ollama service and docs

## Summary

Added the optional, pinned Ollama Compose profile, a one-shot model puller, AI/secrets configuration passthrough, NVIDIA override, developer setup instructions and ADR 0100. The existing `taskpilot_taskpilot-ollama-data` volume is declared external to reuse the lead's pre-pulled model without Compose ownership warnings. The scoped AI check passed; the model was already in the volume, so the observed pull duration is not a cold-download benchmark.

## Files

- `docker-compose.yml`
- `docker-compose.gpu.yml` (new)
- `.env.example`
- `docs/dev/running-locally.md`
- `docs/adr/0100-ollama-compose-runtime.md` (new)
- `docs/orchestration/ai-provider-ollama/ws3-report.md` (new)

## Decisions implemented (O-ids / C-ids)

- O5: API and worker receive Ollama request/connect timeouts; API model seed passthrough is `OLLAMA_MODEL`.
- O6/C2: `ollama/ollama:0.40.18`, profile `ai`, loopback-only port, `ollama list` readiness check, 60-second start period, persistent model volume and one-shot `ollama-pull`. Neither app service depends on Ollama. NVIDIA GPU reservation is optional and Ollama-only.
- O6: default model is `qwen2.5:3b`; test model is `qwen2.5:0.5b`. The docs cover CPU/RAM and disk expectations, first pull, alternate pulls, admin/seed setup, volume wiping and provider outage behavior.
- O7/C12: both app services receive `Secrets__EncryptionKey` and `Secrets__KeyId`; `.env.example` includes a freshly generated base64 32-byte placeholder marked dev-only.
- O9: documented the local inference cost semantics and pricing configuration example keys.
- C13: API receives `Seed__AiProvider` (empty/off by default) and `OLLAMA_MODEL`.
- C14: exact CI proposal below keeps the current E2E job independent of Ollama.

### New configuration keys

- `OLLAMA_MODEL=qwen2.5:3b` and `OLLAMA_TEST_MODEL=qwen2.5:0.5b`.
- `Seed__AiProvider=` (empty/off), `Secrets__KeyId=dev-1`, `Secrets__EncryptionKey=` (fresh dev-only 32-byte base64 placeholder).
- `Ai__Ollama__RequestTimeoutSeconds=300`, `Ai__Ollama__ConnectTimeoutSeconds=5`.
- `RateLimiting__AiProviderTest__PermitLimit=5`.
- Commented pricing examples: `Ai__Pricing__qwen2.5:3b__InputPerMTokUsd` and `Ai__Pricing__qwen2.5:3b__OutputPerMTokUsd`.

## Tests added

None. This workstream changes Compose and documentation only.

## Verification

| Command / check | Result |
|---|---|
| `docker compose config` | Passed. Warnings only because this worktree has no `.env`; missing required existing stack variables resolve to blank for config rendering. |
| `docker compose --profile ai config` | Passed with the same missing-`.env` warnings; Ollama and ollama-pull resolve with the pinned image and external volume. |
| `$env:OLLAMA_MODEL='qwen2.5:0.5b'; docker compose --profile ai up -d ollama ollama-pull` | Passed. Only the requested Ollama services were started; Compose created this worktree's network and ordinary declared volumes but did not start the other services. |
| `docker compose --profile ai ps -a ollama ollama-pull` | `ollama` healthy; `ollama-pull` exited 0. Pull completed in about 14 seconds (18:32:52 to 18:33:06 local time). The model volume already contained the requested pre-pulled model, so this is not a cold-pull measurement. |
| `docker compose exec ollama ollama list` | Passed; `qwen2.5:0.5b`, 397 MB. |
| `docker compose --profile ai stop ollama` | Passed. No `down -v` was run; the pre-pulled model volume was preserved. |

The lead's pre-populated 0.5b volume explains the short pull time. CI should budget for an uncached model download and network variability; no cold CI download was measured here.

## DECISION items

- **DECISION O6: declare the existing volume external with name `taskpilot_taskpilot-ollama-data`.** This reuses the lead's pre-created volume and avoids Compose's warning that an existing volume was not created by Compose. Alternative rejected: an implicit Compose-managed volume, which would warn on the lead's existing volume and could point the worktree project at a different volume. A clean environment must create this volume with `docker volume create taskpilot_taskpilot-ollama-data` before using the AI profile.
- **DECISION C14: add a separate `e2e-ai` CI job.** The measured 14 seconds was a warm pull from the already populated model volume, not evidence of a reliable cold CI download. Keeping the existing E2E job green without Ollama limits the impact of external model-registry/network variability. The lead should apply this exact job (AI spec filenames are the expected WS5 outputs):

```yaml
  e2e-ai:
    needs: [backend, web]
    runs-on: ubuntu-latest
    steps:
      - uses: actions/checkout@v4
      - uses: actions/setup-node@v4
        with:
          node-version-file: web/.nvmrc
          cache: npm
          cache-dependency-path: web/package-lock.json
      - name: Prepare development environment
        run: cp .env.example .env
      - name: Start compose stack with the AI test model
        env:
          OLLAMA_MODEL: qwen2.5:0.5b
          RateLimiting__Login__PermitLimit: "200"
          RateLimiting__Refresh__PermitLimit: "600"
        run: docker compose --profile ai up --build -d --wait sqlserver rabbitmq api worker web ollama
      - name: Pull the AI test model
        env:
          OLLAMA_MODEL: qwen2.5:0.5b
        run: docker compose --profile ai run --rm ollama-pull
      - name: Install web dependencies
        working-directory: web
        run: npm ci
      - name: Install Playwright browser
        working-directory: web
        run: npx playwright install --with-deps chromium
      - name: Run AI end-to-end tests
        working-directory: web
        env:
          BASE_URL: http://localhost:3000
          E2E_MEMBER_PASSWORD: ChangeMe_Demo!Passw0rd
        run: npx playwright test e2e/api-ai-provider.spec.ts e2e/admin-ai-provider.spec.ts
      - name: Upload Playwright report on failure
        if: failure()
        uses: actions/upload-artifact@v4
        with:
          name: playwright-ai-report
          path: web/playwright-report/
          if-no-files-found: ignore
      - name: Tear down compose stack
        if: always()
        run: docker compose down -v
```

## Requests for changes outside owned files

- Lead: apply the proposed `e2e-ai` YAML job to `.github/workflows/ci.yml` when the AI E2E specs are present. Leave the existing `e2e` job without `--profile ai`.
- Lead: add the ADR 0100 entry to `docs/adr/README.md` index (this file is outside WS3 ownership).

## Git

Branch: `Pablovide/feat-ai-provider-ollama-ws3`. The final commit hash is included in the worker completion message.
