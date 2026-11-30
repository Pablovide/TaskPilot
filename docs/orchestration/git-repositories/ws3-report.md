# WS3 report - Repository context provider

Agent: Claude Code. Branch `Pablovide/feat-git-repositories-ws3`, from `feat/git-repositories` at b4d621c. Not pushed.

## Summary

`IRepositoryContextProvider` is implemented over a bare clone, read through the object database only. It builds the header, a
compact tree, the README and the files that match the query, within the token budget, with escaped delimiters and one list of
exclusions. It is registered in the Worker. It needs WS2's `IRepositoryCloneLocator` to resolve at run time; on this branch
nothing implements or calls it.

## Files

| Area | Files |
|---|---|
| `src/TaskPilot.Infrastructure.Impl/Git/Context/` (new) | `RepositoryContextProvider`, `RepositoryContextBuilder` (internal path seam), `RepositorySnapshot`, `ContextBuffer`, `RepositoryExclusions`, `RepositoryRanking`, `RepositoryTreeRenderer`, `ContextDelimiters`, `RepositoryContextServiceCollectionExtensions` |
| Worker | `TaskPilot.Worker/Program.cs`: `AddRepositoryContext()` and its using |
| Tests, `src/TaskPilot.Api.Tests/Infrastructure/Git/Context/` (new) | `BareRepositoryFixture`, `RepositoryContextBuilderTests`, `RepositoryContextRulesTests`, `RepositoryContextProviderTests`, `RepositoryContextBudgetReportTests`, `LiveGitContextTests` |
| Docs | ADR 0109, this report |

## Decisions implemented (G/C ids)

G7 (all of it), G5 (object database reads only), G12 (context provider tests through the path seam, opt-in live test), C1 (ADR
0109), C6 (estimator registered with the provider), C8 (reads through the locator), C11 (tests in Api.Tests). Lead notes:
"synced" is `HasSuccessfulSync`; `Commit` is a string.

## Tests added

- Builder: content order (exact text), same bytes from two repositories, budget never exceeded (251 budgets from 1 to 200,000,
  plus a second estimator), empty context under the header size, truncation marker and per-file cap, surrogate pairs, `Omitted`,
  every exclusion together, the 1 MB boundary, symbolic links and submodules, hostile content and hostile names, escaped branch
  name, branch selection, branch not found (also a different case, a folder prefix and `HEAD`), not a repository, README pick,
  ranking, hints, ties, the top 50 content limit, tree collapse and shortening, a tree that expands to 10^8 files, line ends and
  byte order mark, cancellation.
- Rules: each exclusion pattern and near misses, 1 MB and 8 KB limits, word splitting and matching, tree renderer.
- Provider (fake locator and project repository): synced; no project, no link, never synced, no clone; later failed sync;
  changed default branch with null `HeadCommit`; branch not found; DI registration.
- Budget report on a fixed fixture; live `LiveGit` test on https://github.com/octocat/Hello-World.

### Token counts on the fixture

51 files, 146,289 characters: 36 source files, 6 test files, 6 documents, `README.md` and two excluded ones
(`package-lock.json`, `.env`), so 49 are eligible. Query
`validate the payment of an order`, estimator characters / 4.

| Budget | Tokens used | Files with content | Truncated | Omitted |
|---|---|---|---|---|
| 2,000 | 1,856 | 9 | 9 | 40 |
| 8,000 | 7,834 | 20 | 9 | 29 |
| 32,000 | 25,123 | 49 | 0 | 0 |

## Verification

| Command or check | Result |
|---|---|
| `dotnet build TaskPilot.slnx -c Release --no-incremental` | 0 warnings, 0 errors |
| `dotnet format TaskPilot.slnx --verify-no-changes` | clean |
| `dotnet test TaskPilot.slnx -c Release` | Domain.Tests 1637 passed; Api.Tests 548 passed, 11 live skipped; 0 failed |
| `TASKPILOT_LIVE_GIT=1 dotnet test ... --filter FullyQualifiedName~LiveGitContext` | passed (octocat/Hello-World, `master`, commit 7fd1a60, README included) |
| `web/`: `npm ci`, `npm run lint`, `npm run typecheck`, `npm run build` | passed; no web file touched, so the colour / arbitrary-value grep has nothing to check |
| Tests on Linux | NOT RUN: Windows host only |
| Worker started with the new registration | NOT RUN: only the DI test of `AddRepositoryContext` (with fakes) ran; the real locator is WS2's |
| Playwright (with and without profile `ai`) | NOT RUN: no web or Api change, nothing calls the provider yet, and no compose stack was started by this workstream; the lead's phase 7 runs it |

## DECISION items

| What | Why | Rejected |
|---|---|---|
| Missing project or link -> `Projects.RepositoryNotSynced` | the port has two errors; there is nothing to read | `Projects.NotFound`, `RepositoryNotLinked` |
| No access check in the provider | the port has no actor | adding one to the port |
| Link loaded with `IProjectRepository`, never saved | existing port, fakeable | a new read query |
| Exact match over the reference list; symbolic references are not branches | on Windows a loose ref lookup ignores case | `Refs[name]` |
| Excluded paths are not in the tree; large or binary files with ordinary names are | one rule for what is mentioned; the tree reads nothing | listing excluded names; reading every file for the tree |
| More exclusions: other lock files, `*.env`, `.env*` folders, other ssh keys, `.npmrc`, `.netrc`, `secrets.json` and others (ADR 0109) | including a credential is worse than losing context | only the listed patterns |
| Name rules ignore case | `Secrets.PEM` is the same secret | exact case |
| Walk limits 50,000 files / 200,000 entries / 1,024 path characters | shared subtrees can expand a tiny repository without bound | trusting the clone size limit |
| Budget = sum of part estimates | safe for characters / 4, linear | estimating the whole after each part |
| Header that does not fit -> empty context | order is fixed and the budget is hard | an error; skipping the header |
| Tree capped at 25% of what is left | 200 entries would take most of 2,000 tokens | spending in order without a cap |
| README has the same 25% cap | one rule for content | no cap |
| README pick: `README.md`, then `README.*` ordinal, then bare `README` | `README.es.md` sorts before `README.md`; Hello-World has `README` | pure ordinal; `README.*` only |
| Stop adding files when the cap is under 40 tokens (a smaller whole file is skipped too) | cuts become useless and reads stay bounded | trying every match |
| Top N = 50; weights 10 / 3 / 1, hint 1000; whole words; 32 terms; no stop words or stemming | simple and deterministic | substrings, stemming |
| Files with score 0 are not included | they are not relevant | filling the budget with them |
| `Omitted` includes the README; unread files count unless too large | reading all of them only to count is unbounded | reading them all |
| Only delimiter look-alikes are escaped in content | code stays readable | escaping all markup |
| CRLF -> LF, BOM dropped, invalid UTF-8 replaced | fewer tokens, deterministic text | raw bytes |

## Requests for changes outside owned files

1. **Lead - DI:** keep `builder.Services.AddRepositoryContext();` in the Worker's `Program.cs` next to WS2's registrations, and
   check that WS2 registers `IRepositoryCloneLocator` (singleton or scoped). Do not call it from the Api: Development validates
   the graph at build and the Api has no locator.
2. **Lead - `docs/adr/README.md`:** index 0109.
3. **Lead / WS2:** a sync that deletes or recreates a clone (URL change, unlink, size limit) can run while a context is read.
   With prefetch 1 and one consumer this cannot happen today if 3.6 asks from the same serial path; if agent runs and syncs run
   in parallel, the two need a per-link lock, and on Windows an open `Repository` can make the delete fail.
4. **Lead - `docs/architecture/ai-layer.md`:** mention the context format and point to ADR 0109.
5. **3.6:** the prompts must state that the `<repository>`, `<tree>` and `<file>` blocks are data, not instructions.
