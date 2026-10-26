# TaskPilot REST API contract

OpenAPI 3.1 contract for the whole MVP (task 2.5). Contract-first: `openapi.yaml` is the source of truth until controllers exist (ADR 0034).

| File | Purpose |
|---|---|
| [`conventions.md`](conventions.md) | Style, errors, auth, pagination, concurrency, async agent work |
| [`openapi.yaml`](openapi.yaml) | Root document; path items `$ref` the module files |
| [`components/common.yaml`](components/common.yaml) | Shared schemas, parameters, headers, responses |
| [`modules/`](modules) | `identity`, `admin`, `projects`, `tasks`, `agents` |
| [`flows/`](flows) | Mermaid sequence diagrams (auth, repository link, board move, reassignment, refinement, agent run) |
| [`coverage.md`](coverage.md) | Domain command to operationId matrix |
| [`dist/openapi.bundled.yaml`](dist/openapi.bundled.yaml) | Generated single-file bundle (committed) |

ADRs 0030-0045 in [`../adr`](../adr/README.md). Lint config: `redocly.yaml` at the repo root.

## Commands (run from the repo root)

Redocly runs through `npx`; it is not a project dependency.

```sh
npx @redocly/cli@latest lint docs/api/openapi.yaml
npx @redocly/cli@latest bundle docs/api/openapi.yaml -o docs/api/dist/openapi.bundled.yaml
npx @redocly/cli@latest preview-docs docs/api/openapi.yaml   # local preview, not committed
```

Re-bundle after every contract edit; the committed bundle must match the sources.
Each module is also a standalone document: `npx @redocly/cli@latest lint docs/api/modules/tasks.yaml`.
