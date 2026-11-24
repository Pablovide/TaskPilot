# ADR 0100 - Ollama compose runtime

- Status: Accepted
- Date: 2026-11-24
- Implements: O5, O6, O7, O9, C2, C12-C14 of task 3.5a (`docs/orchestration/ai-provider-ollama/contract.md`)
- Relates to: [0008](0008-installation-wide-ai-provider-config.md), [0061](0061-compose-health-and-startup-order.md), [0062](0062-compose-e2e-ci.md), [0094](0094-provider-neutral-llm-client-contract.md), [0096](0096-activity-model-cost-and-pricing-port.md)

## Context

TaskPilot needs a local LLM provider available to both application hosts without making the ordinary development stack depend on it. The development model should be usable on CPU, with an optional GPU runtime, and model downloads should be explicit and persistent.

## Decision

- Ollama runs only under Compose profile `ai`, pinned to `ollama/ollama:0.40.18`, and publishes only `127.0.0.1:11434` on the host. Its healthcheck runs `ollama list`, which checks the server instead of only checking the CLI binary. A 60-second start period allows a cold start.
- `ollama-pull` uses the same image and profile, waits for Ollama health, pulls `${OLLAMA_MODEL}` and exits without restarting. The API and worker have no Ollama startup dependency; a stopped provider is a runtime condition surfaced by `TestAiProvider`.
- Models persist in `taskpilot-ollama-data` at `/root/.ollama`. The existing project volume is named `taskpilot_taskpilot-ollama-data`; Compose declares it external to avoid the warning about a volume created outside Compose. Fresh environments must create this named volume before using the profile.
- `qwen2.5:3b` is the default development model, balancing structured-output quality with CPU use. The smaller `qwen2.5:0.5b` is reserved as the test/CI model. Download size, inference time and RAM use depend on the host and quantization.
- The optional `docker-compose.gpu.yml` reserves NVIDIA GPU devices for Ollama only. CPU remains the default.
- The API and worker receive the secret-protection key and id and Ollama timeout settings; API additionally receives the seed provider/model and TestAiProvider rate limit. `.env.example` includes a freshly generated development-only base64 placeholder key; production must provide its own key.

## Consequences

- The default stack remains usable without downloading a model. An AI-profile startup persists the model across container recreation.
- The external volume avoids Compose claiming or replacing the pre-pulled model volume; creating the external volume is an extra setup step on a clean host.
- Rejected: publishing Ollama on all interfaces (unnecessary exposure), using `latest` (non-reproducible), making application startup depend on Ollama (provider outage would prevent app startup), and making GPU support mandatory (not available on every host).
