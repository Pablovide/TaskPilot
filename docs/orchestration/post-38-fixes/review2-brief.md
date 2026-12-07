# Review 2 - confirm review 1 fixes (agent: Claude Code), last cycle

Same rules as `review1-brief.md` (read-only on product code, no Docker start/stop, never ask, never push). Read `review1.md` and the
"Review 1 triage" lines of `status.md`.

1. Confirm each fix R1-01..R1-09 at the current branch head (file:line and test name as evidence); for R1-01..R1-03 try at least
   two new counter-examples against `SearchMatcher` / `EditSet` (numbered files, mixed numbered replacements, CRLF, ambiguity after
   stripping) by reading the code and, if useful, a throwaway console project OUTSIDE the repository.
2. Re-check (c) and (f) only where the fixes touched code; report new findings with the same table format.

Output: `docs/orchestration/post-38-fixes/review2.md` committed on your branch (caveman-commit, no attribution, no
Co-Authored-By); worker_done carries the confirmation list and any new findings.
