# ADR 0105 - Repository access ports

- Status: Accepted
- Date: 2026-11-30

## Context
The URL allow-list, the clone store and the context provider are built separately and must stay provider neutral (D2, ADR 0004,
0009). The context port of ADR 0023 took a repository path, which would expose where clones live (G7, C8).

## Decision
In `TaskPilot.Domain.Contracts`, with no path and no LibGit2Sharp type in any signature:
- `Projects/Repositories`: `IRepositoryUrlPolicy.EnsureAllowed(url)` (`Projects.RepositoryHostNotAllowed`), and
  `IRepositoryCloneStore` (`SyncAsync(RepositorySyncTarget)` returns `RepositorySyncOutcome`; `DeleteAsync`). A business failure
  is a failed `Result` whose error comes from `RepositorySyncFailures.ToError` and is read back with `TryGetFailure`;
  infrastructure problems throw. The credential travels encrypted in the target.
- `Agents/Llm`: `IRepositoryContextProvider` keeps its home. `RepositoryContextRequest.Create(projectId, branch, query,
  tokenBudget, pathHints)` requires a non-empty query, a budget of 1 to 200000 tokens, a valid branch name or null and at most
  100 relative hints without `..` (backslashes become `/`). `RepositoryContextResult(Context, TokensUsed, Commit, Files, Omitted)`.
- `ITokenEstimator` with `CharacterTokenEstimator` (characters / 4 rounded up, C6), both in Domain.Contracts because they are
  pure. The estimate used by `MeaiLlmClient` for missing usage is unchanged.
- Inside Infrastructure only: `internal IRepositoryCloneLocator` (where the clone of a link is) and `GitOptions` (section `Git`),
  bound and validated at startup in both hosts. A host that is configured wrongly does not start.

## Options considered
- A path in the request or in a port result: rejected, a path from a caller could reach other files, and it ties the port to one
  storage layout.
- A failure enum in a second result type for the clone store: rejected, ADR 0005 uses `Result` and `DomainError` for failures.
- Moving the context port to the Projects module: rejected, its consumers are the agent stages; the request needs only ids and
  values from Common. `Commit` is therefore a string, since `CommitSha` belongs to Projects.
- Falling back to defaults on invalid `Git` settings: rejected, a typo could silently change the allow-list or a limit.

## Consequences
- ADR 0023 still holds: every request has an explicit budget and the result reports the tokens used.
- The context provider needs the clone and the link's state, so it runs where the clones are (the Worker).
- `RepositoryUrl.ToString()` is for display; code that connects uses `Url.Value.AbsoluteUri`.
