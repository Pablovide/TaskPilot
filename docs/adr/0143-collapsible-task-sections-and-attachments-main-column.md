# ADR 0143 - Collapsible task detail sections and attachments in the main column

- Status: Accepted
- Date: 2026-12-07

## Context

The task detail grew to nine sections in one page, and attachments sat in the narrow side panel where long file names and
per-file actions (download, remove) do not fit.

## Decision

- Every section is a `CollapsibleSection` (code-only): `<h2><button aria-expanded aria-controls>` with title and count or status;
  the content is not rendered while collapsed. Data hooks and the agent-run polling stay in the section component, outside the
  content.
- Defaults are `sectionDefaults` (`web/src/lib/sections.ts`). A default never collapses an open section: a condition (Backlog,
  run active, Review) only opens, a list keeps the answer of its first loaded count.
- The user's choice is stored in `localStorage` as `taskpilot.section.<userId>.<sectionId>`, for all tasks, with `try/catch`.
- Links to a comment, an answer box or "Cancel run" open the section for the visit without changing the stored choice.
- The change proposal is a section of its own, so collapsing a finished run does not hide the proposal of a task in Review.
- Attachments move to the main column under Description; Links stay in the side panel.

This departs from Figma 2:257 (attachments in the side panel, a comments / memory / activity tab strip, proposal behind a button).

## Options considered

- Native `<details>`: rejected, it renders hidden content and its summary cannot carry a heading plus separate actions cleanly.
- Per-task stored state: rejected, the preference is about how a person reads tasks, and it would grow without bound.
- Server-side preferences: rejected, needs an API for a cosmetic setting.

## Consequences

Content inside a collapsed section is not in the DOM: drafts typed in a composer are lost when it is collapsed, files can be
dropped on Attachments only while it is open, and tests must expand a section before reading it.
