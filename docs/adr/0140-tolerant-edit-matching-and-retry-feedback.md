# ADR 0140 - Tolerant edit matching, whole-file edits and retry feedback

- Status: Accepted
- Date: 2026-12-07
- Implements: C12-C14, C16 of the post-3.8 fixes
- Amends: [0130](0130-edit-model-validation-and-diff.md), [0118](0118-structured-call-helper.md)

## Context

With a small local model, pipeline runs ended after three invalid answers. The model had to reproduce file text exactly, the
feedback only named the broken rule, and the run showed a generic reason.

## Decision

- A `Modify` search is matched exactly first, then after undoing section escaping, then line by line ignoring leading and
  trailing whitespace, then without copied line-number prefixes. Every step requires exactly one match; the rules are in
  `docs/architecture/agents/pipeline.md`.
- New edit kind `replaceFile`: the whole new content of an existing file of at most `WholeFileMaxBytes` (8192).
- The implementer sees the files with numbered lines (template `implementer.v2`).
- A violation is `Edit #i (path): rule` plus, for a search that was not found, the 3 closest file lines, delimited and escaped
  as untrusted data. The rejected model text is still never sent back (ADR 0118).
- The first line of the last violation is stored as `FailureDetail`.
- The implementer call has its own timeout (`ImplementerTimeoutSeconds`, 600). A call that passes its timeout is reported as
  `ProviderTimeout` and not retried.
- Token budgets are unchanged: the reproduced runs used at most 18.9k of 50k.

## Options considered

- Fuzzy replacement of the most similar block: rejected, it can silently edit the wrong place.
- Only whole-file edits: rejected, too expensive for large files.
- Retry after a timeout: rejected, it triples the wait with the same likely result.

## Consequences

An accepted edit can differ from the search in indentation or line ends; the human still reviews the diff. Model quality
remains a limit and is measured (G6), not hidden.
