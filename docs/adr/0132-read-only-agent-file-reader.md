# ADR 0132: Read-only agent file access and review APIs

- Status: Accepted (amended by [0164](0164-agents-deliver-to-git.md) and [0166](0166-push-safety-and-test-hosts.md): the reader is still read-only, but a
  delivery now writes the proposal to the remote repository)
- Date: 2026-12-04

## Context

Pipeline stages need files from the repository snapshot captured in the Worker clone. The pipeline returns a reviewable patch and
task summaries; it must never change the clone or remote repository (ADR 0009).

## Decision

The Worker file reader resolves a working branch head when present and otherwise the synced default branch head. It reads blobs
directly from the commit tree, applies the repository context exclusion rules and size limit, and reports missing, invalid,
excluded, oversized and binary paths without returning content. The reader performs no checkout or Git write. The API exposes
run stage detail only on the single-run endpoint, returns proposal metadata and the stored patch behind ProjectAccess, and
stores human task summaries append-only with ProjectAccess and cursor paging.

## Consequences

Structured edits can be validated against a stable commit without a working tree. Changes remain proposals for human review;
the patch download uses the stored UTF-8 diff without a BOM and sets attachment and no-sniff headers. Summary reads are newest
first and paged, and summary writes do not replace earlier notes.
