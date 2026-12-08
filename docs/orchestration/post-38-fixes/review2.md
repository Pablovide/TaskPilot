# Review 2 - confirm review 1 fixes (read-only, last cycle)

Reviewed at 53acebb (fix commit 5d4d94b). `dotnet test src/TaskPilot.Domain.Tests -c Release` filtered to `TolerantEditTests` and
`EditSet`: 44 passed. Counter-examples ran against `EditSet.Apply` from a throwaway console project outside the repository.
NOT RUN: full test suites, web lint / typecheck / build, Playwright (`logic.spec.ts` was read only), any request against the stack.

## Confirmation of R1-01..R1-09

| ID | Verdict | Evidence |
|---|---|---|
| R1-01 | fixed | `EditSet.cs:184-185`; test `EditSetReplaceFileOfNumberedFileKeepsRealPrefixes`; original case now keeps `1\| ` / `2\| ` |
| R1-02 | fixed | `SearchMatcher.cs:41`; test `EditSetModifyNumberedSearchKeepsRealNumberedLinesInReplacement`; original case keeps `7\| seven` |
| R1-03 | fixed | `SearchMatcher.cs:36`; test `EditSetModifyNumberedSearchInNumberedFileIsNotStripped`; original case is `SearchNotFound` |
| R1-04 | fixed | `web/src/lib/api/retry.ts:38` matches `RetryAgentRunService.cs:126`; `web/e2e/logic.spec.ts:581` adds Failed and Syncing |
| R1-05 | fixed | `docs/api/flows/agent-run.md:63`, `docs/api/flows/reassignment.md:37` describe `RetryAgentRun` (residue: R2-04) |
| R1-06 | fixed | `docs/architecture/state-machines/task-status.md:113` (row 12) |
| R1-07 | fixed | `docs/architecture/state-machines/refinement-round.md:62` |
| R1-08 | fixed | `docs/domain/rule-coverage.md:192`; both cited tests exist (`TaskItemReassignTests.cs:119,130`) |
| R1-09 | fixed | `docs/adr/0127-agent-handover-service.md:3,34` |

## Counter-examples (`\n` = line end)

| File | Edit | Result |
|---|---|---|
| `foo\nbar\nfoo\n` | search `9\| foo` | `SearchAmbiguous` (correct; no test covers ambiguity after stripping) |
| `a\r\nb\r\nc\r\n` | search and replace both numbered, two lines | `A\r\nB\r\nc\r\n` (correct) |
| `a\r\n\r\nb\r\n` | numbered `replaceFile` with a blank `2\|` | `a\r\n\r\nc\r\n` (correct) |
| `title\n3\| cell\nfoo\n` | search `3\| foo` | `SearchNotFound` (safe refusal) |
| `a\r\nb\r\n` | search `1\| a`, replace two numbered lines | `a\nz\r\nb\r\n` (R2-01) |
| `x\ny\n` | numbered search, replace `1\| x2\ny2` | `1\| x2\ny2\n` (R2-02) |
| `title\n3\| cell\n` | numbered `replaceFile` | prefixes written into the file (R2-02) |

## New findings

| ID | Severity | Area | File:line | Finding | Suggested fix |
|---|---|---|---|---|---|
| R2-01 | low | c | `SearchMatcher.cs:112-121` | The exact step converts the replacement to CRLF only when the search spans lines. A one-line search with a multi-line replacement leaves a CRLF file with mixed line ends. Not introduced by 5d4d94b. | In a CRLF file, always pass the replacement through `WithLineEnds`; add a test. |
| R2-02 | low | c | `SearchMatcher.cs:41`, `EditSet.cs:184-185` | Trade-off of the fix: a partly numbered replacement or `replaceFile`, or a numbered one for a file holding any `n\| ` line, is applied with the prefixes in it. It shows in the proposal diff, so it is not silent. | Accept and record, or refuse such an edit with a hint instead of applying it. |
| R2-03 | low | c | `SearchMatcher.cs:54-55,85` | A search of only blank numbered lines (`1\|\n2\|`) strips to a bare line end; on file `a\n` it applies and gives `az`. Very unlikely input. Not introduced by 5d4d94b. | Return `NotFound` when the stripped search is whitespace only. |
| R2-04 | low | a | `docs/adr/0040-assignee-resource-and-agent-handover.md:21`, `docs/api/coverage.md:161` | Both still present retry as the two-step hand-over or as an open request with no endpoint. | Note ADR 0141 in the 0040 header and close the coverage bullet. |

## Re-check of (c) and (f)

- **(c): pass.** No high finding: no ambiguous match is accepted, and stripping no longer rewrites a real numbered line of the
  file. Terminal reasons were not touched by the fix.
- **(f): pass.** The only UI code change is the retry condition; it adds no styling and keeps the same disabled reason text.
