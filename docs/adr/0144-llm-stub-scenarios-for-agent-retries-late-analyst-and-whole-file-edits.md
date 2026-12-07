# ADR 0144 - LLM stub scenarios for agent retries, late analyst and whole-file edits

- Status: Accepted
- Date: 2026-12-07

## Context

The E2E Ollama stub needs deterministic scenarios for reproducing post-3.8 pipeline retry and analyst timing behavior, and for
exercising the new whole-file edit kind. Existing scenarios do not retain pipeline run state per task or delay analyst output
under a dedicated marker.

## Decision

- `[stub:pipeline-retry-pass]` starts a run at each Planner call. Its first run returns an invalid README search on every
  Implementer attempt; every later run returns the passing modify/create edits. State is isolated by task key, falling back to
  the task title, and `/__stub/reset` clears it.
- `[stub:analyst-late]` returns the normal ready/questions output after `STUB_ANALYST_LATE_MS`, default 5000 milliseconds.
- `[stub:pipeline-whole-file]` returns exactly one `replaceFile` edit containing the entire new README text.
- Existing marker behavior stays unchanged; the stub continues to log scenario and status only, without prompt content.

## Options considered

- Count Implementer calls as runs: rejected, because validation retries happen within one run; a new Planner call is the run
  boundary.
- Share the retry counter across tasks: rejected, because E2E order would affect outcomes and invalidate isolation checks.

## Consequences

The reset endpoint remains deterministic across tests. The E2E fixture can reproduce three invalid attempts followed by a
passing fresh run and can coordinate a task move while an analyst call is in flight.
