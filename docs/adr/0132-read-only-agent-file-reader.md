# ADR 0132: Read-only agent file access and review APIs

- Status: Accepted
- Date: 2026-12-04

## Context

Pipeline stages need files from the repository snapshot captured in the Worker clone. The pipeline returns a reviewable patch and
task summaries; it must never change the clone or remote repository (ADR 0009).

## Decision

The Worker file reader resolves a working branch head when present and otherwise the synced default branch head. It reads blobs
directly from the commit tree, applies the repository context exclusion rules and size limit, and reports missing, invalid,
excluded, oversized and binary paths without returning content. The reader performs no checkout or Git write. Proposal, patch
download, and summary APIs remain pending implementation and their tests in this worktree.

## Consequences

Structured edits can be validated against a stable commit without a working tree. Changes remain proposals for human review.
The API and summary portions of this ADR require follow-up before integration.
