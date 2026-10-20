# ADR 0001 - Record architecture decisions

- Status: Accepted
- Date: 2026-10-20

## Context

Document consequential architecture choices as numbered ADRs with status, context, decision, considered alternatives, and consequences. The workstream deliverables define this record format.

## Decision

Store accepted decisions in docs/adr/0001-*.md and link them from architecture documentation.

## Options considered

- Keep decisions in chat, commit messages or the TFG report only: rejected because they are not versioned next to the code and cannot be linked from the architecture documents.
- One large architecture document: rejected because a single file cannot record when and why one decision changed without rewriting history.

## Consequences

Every consequential decision gets a numbered file with a status. `Proposed` marks decisions that still need the project owner's confirmation. Superseding a decision means a new ADR, not editing an accepted one.
