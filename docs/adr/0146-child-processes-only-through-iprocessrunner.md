# ADR 0146 - Child processes only through IProcessRunner

- Status: Accepted
- Date: 2026-12-08

## Context

Until now the review rule was "no `Process.Start` in production code". The Claude Code CLI provider (contract C3) has to
run an executable.

## Decision

- A port `IProcessRunner` (Infrastructure.Contracts, `TaskPilot.Infrastructure.Processes`) is the only way to run a child
  process. Arguments are a list (never a shell string), the given environment replaces the inherited one, input goes to
  stdin, output is capped, and timeout and cancellation stop the process tree.
- The rule is amended: `Process.Start` and `ProcessStartInfo` may appear only in the one `IProcessRunner` implementation
  in Infrastructure.Impl, and only the Claude Code adapter uses that port.
- Git is still never executed. The push of ADR 0164 uses LibGit2Sharp too, not a process.
- The request and the result are plain classes, not records, so no generated `ToString` can print a credential.

## Options considered

- Call `Process` directly from the adapter: rejected, the adapter could not be tested without a real executable and the
  review grep would have nothing to anchor to.
- A process library package: rejected, no new packages.

## Consequences

The review check becomes "`Process.Start` / `ProcessStartInfo` appear only in the runner file". Any other use of the port
needs a new ADR.
