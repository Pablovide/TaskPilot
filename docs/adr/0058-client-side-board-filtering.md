# ADR 0058 - Client-side board filtering

- Status: Proposed
- Date: 2026-10-27

## Context
The board shows five columns with a search box and an assignee filter (All / Humans / AI Agent / Blocked).

## Decision
GetBoard returns the whole board once; search (title or key, case-insensitive) and the filter run in the browser. Column
counts show the filtered number so they match the visible cards. The filter is a real `tablist` with arrow keys/Home/End.
The status tag on a card is derived (Blocked when blocked, Done in the Done column) because the domain has no free-form tag.

## Options considered
- Server-side filtering: rejected, needs query parameters and round trips for a small board.
- Counts always total: rejected, a count that disagrees with the cards is confusing.

## Consequences
Filtering large boards is limited by what one GetBoard response holds; revisit with paging.
