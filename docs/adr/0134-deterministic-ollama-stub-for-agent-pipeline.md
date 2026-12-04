# ADR 0134 - Deterministic Ollama stub for agent pipeline

- Status: Accepted
- Date: 2026-12-04
- Implements: P12, C9, C24, C25 of tasks 3.7 + 3.8
- Relates to: [0122](0122-deterministic-ollama-stub-for-analyst-e2e.md), [0124](0124-stage-records-structured-edits-and-proposal-shape.md)

## Context

Pipeline end-to-end coverage needs deterministic planner, implementer, and reviewer responses through the same Ollama `/api/chat`
stub as analyst refinement. Ollama sends the JSON schema body in `format` without the schema catalogue name, and pipeline tests
need per-task reviewer state plus an observable memory echo.

## Decision

- Keep the fixture Node-built-ins-only and detect stages by schema properties: `steps` means planner, `edits` means implementer,
  and `comments` means reviewer. Requests without those properties retain the 3.6 analyst response path.
- Pipeline markers select pass, first-review-bounce, always-bounce, missing-context, invalid-edit, and delayed scenarios. Reviewer
  counters are keyed by the task key in the task section. The fixture edits `README` and creates `docs/taskpilot-e2e.md` for the
  `octocat/Hello-World` test repository.
- `GET /__stub/last-memory-hash?taskKey=...` returns the first 16 hexadecimal characters of SHA-256 for the latest memory section,
  or `null` when it is empty. This remains a test-only endpoint and does not change model output.
- The pipeline slow response uses `STUB_SLOW_MS`, defaulting to 8000 ms, and cancels its timer on client disconnect. Logs contain
  scenario and stage only, never prompt content.

## Options considered

- Detect the schema by its catalogue name: rejected because the Ollama request contains only the schema body.
- Add a test repository endpoint: rejected because the fixture repository is already public and the host allow-list is configured
  outside this test-only stub.

## Consequences

Pipeline API tests can assert strict output members and repeatable review-loop behavior without a model download. WS5b uses isolated
projects linked to the public `octocat/Hello-World` repository; outbound-network tests skip with the observed reason when it cannot
be reached. The tests verify proposal patches and memory hashes through this fixture. Worker restart tests use both E2E Compose
files so recovery timings match the stack. The fixture remains limited to the request shapes and test controls needed by TaskPilot.
Because the Worker validates every answer against the generated schema (exact enum members), the stub's answers must use the schema's
wire casing (`modify`, `pass`, findings `design` / `pattern` / `other`); a spec whose scenario is blocked by a known defect keeps its
assertions and is marked `test.fail` with the defect id, so a fix surfaces as an unexpected pass.
