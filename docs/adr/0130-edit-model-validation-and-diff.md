# ADR 0130 - Edit model, validation and unified diff

- Status: Accepted
- Date: 2026-12-04
- Implements: P6, P7, C9, C10, C11 of tasks 3.7 + 3.8
- Relates to: [0009](0009-read-only-git-repository-access.md), [0124](0124-stage-records-edits-and-proposal-shape.md),
  [0126](0126-ports-for-the-pipeline-and-the-hand-over.md), [0129](0129-pipeline-handler-stage-flow-and-resume.md)
- Amended by: [0166](0166-push-safety-and-test-hosts.md) (CI files are refused while agent push is on; the stored edits are applied again for the agent's commit, so
  "nothing may ever be applied to a repository" no longer holds, [0164](0164-agents-deliver-to-git.md))
- Amended by: [0140](0140-tolerant-edit-matching-and-retry-feedback.md) (matching tolerance, `ReplaceFile`, violation format)

## Context

The implementer answers with structured edits (`ProposedEdit(Path, Kind, Search?, Replace?, Content?)`) instead of a free patch,
so TaskPilot can check them against the clone and render the diff the reviewer and the human see. Nothing may ever be applied to
a repository (ADR 0009), and production code never runs `git` (C29).

## Decision

- `EditSet.Apply(edits, files, maxEditBytes)` (`Agents/Pipeline/Edits`) is pure: strings in, `FileChange(Path, Kind, Old, New,
  EditCount)` list or the first violation out. It receives the `RepositoryFileState` of every file the planner listed to change
  (read once per implementer attempt at the base commit); an edit of any other path is refused.
- Rules, in order per edit: path syntax (`EditPaths`: not empty, at most 400 characters, no control character, `/` separators,
  relative, no empty, `.` or `..` segment, no `.git` segment in any case); reader status (Excluded, TooLarge, Binary, Invalid
  refused); running total of `Search + Replace + Content` UTF-8 bytes <= `MaxEditBytes` (200 KiB); Modify: the file exists,
  `Search` non-empty and found exactly once in the current content (overlapping matches count), `Replace` not null (may be
  empty); Create: the path is absent and `Content` is non-empty; Delete: the path exists. Edits of one path apply in order on the
  evolving content (create then modify works; create then delete is a no-op). A set whose net effect is empty is refused.
- A violation reads `edit <n> (<path>): <rule>` (path without control characters, at most 200 characters); it is the
  structured-call validation message, so the helper retries with it and escalates Blocked after three invalid answers.
- CRLF: a Modify whose `Search` uses LF and is not found literally in a CRLF file is matched once more with CRLF line ends (the
  replacement converted the same way), so the file keeps its line ends; nothing else normalises line ends.
- `UnifiedDiffRenderer` renders Git's format: `diff --git a/p b/p`, `new file mode 100644` / `deleted file mode 100644`,
  `--- a/p` or `--- /dev/null`, `+++ b/p` or `+++ /dev/null`, hunks with 3 lines of context (changes at most 6 equal lines apart
  share a hunk), Git-style ranges (`-0,0` for an empty side, the count omitted when 1), and `\ No newline at end of file` after a
  last line without terminator. A line keeps its own terminator, so CRLF survives and a changed line end is a changed line. The
  line diff is Myers' algorithm after trimming the common prefix and suffix; above 2000 differences the middle part is rendered
  as removed then added (valid, not minimal). A test runs `git apply --check` and `git apply` on the output when a git binary
  is on the PATH (skipped with the reason otherwise).
- The reviewer also gets `ChangedContentExcerpt`: the new lines within 20 lines of each change, numbered.

## Consequences

- The patch stored on the proposal is exactly what `git apply` takes; the patch download (WS3) returns it byte for byte.
- An empty new file cannot be proposed (no portable diff for it); deleting an empty file renders the Git header only.
- Alternatives rejected: a free-form patch from the model (unverifiable, often not applicable), normalising files to LF (every
  line of a CRLF file would change), refusing an LF search on a CRLF file (most models write LF).
