# ADR 0109 - Repository context provider

- Status: Accepted (amended by [0164](0164-agents-deliver-to-git.md): the context stays read-only and the agent still has no tool, but TaskPilot can push the
  validated edits of a succeeded run)
- Date: 2026-11-30

## Context
The agents of 3.6/3.7 need a bounded, deterministic view of a project's repository (ADR 0023, 0105, G7). The clone is bare and
only the Worker has it (G5, C7). Everything in it is text that whoever can push to the repository controls.

## Decision
`Infrastructure.Impl/Git/Context` implements `IRepositoryContextProvider`. `AddRepositoryContext()` registers it with
`CharacterTokenEstimator`; only the Worker calls it, because it needs `IRepositoryCloneLocator`.

**Reading.** The link is loaded through `IProjectRepository` and never changed. No successful sync
(`HasSuccessfulSync`), no clone, no project or no link is `Projects.RepositoryNotSynced`. The branch (the request's, else the
link's default) must be a direct reference with exactly the name `refs/remotes/origin/<branch>`, else `Projects.BranchNotFound`.
Only the object database is read: the commit's tree and blobs, without filters. There is no checkout and nothing is run.
Symbolic links and submodules are skipped. The walk is breadth first in ordinal order and stops at 50,000 files, 200,000 entries
or 1,024 characters of path, and the tree says that the listing is incomplete.

**Content,** in order: `<repository name="host/owner/name" branch commit />`, `<tree>`, the README, the relevant files. Without
room for the header the context is empty.
- Budget: each part is measured with `ITokenEstimator` and appended only if it fits what is left. With characters / 4 rounded up,
  the sum of the parts is never below the estimate of the whole.
- Tree: entries to depth 4, at most 200, folders opened level by level, with file counts for what is closed. It takes at most
  25% of what is left, with fewer entries if needed.
- README and files: each takes at most 25% of what is left. A longer one is cut, at a line end when that keeps half of it, and
  ends with `[truncated]`. No file is added once that share is under 40 tokens.
- README: `README.md` in any case, else the first `README.*` in ordinal order, else `README`; at the root only.
- `Omitted` counts the README and the matching files that the budget left out. Excluded files are not counted. A matching file
  that was never read counts unless its size excludes it.

**Relevance.** The query is split into at most 32 distinct lower-case words of two characters or more; identifiers split on
camelCase, `_`, `-`, `/`, `.`. Words match whole. A word in the file name scores 10, in a folder 3. The 50 best by path score
(ties: shorter path, then ordinal) also get 1 for each query word in their content. A path hint (exact file or folder) adds 1000.
Files with score 0 are left out. Order: score, shorter path, ordinal.

**Exclusions** are in `RepositoryExclusions`: folders `node_modules`, `bin`, `obj`, `dist`, `build`, `.git`, `vendor` and
`.env*`; `*.min.*`; lock files; files over 1 MB; binary files (known extensions, or a NUL in the first 8 KB); secret-looking
names (`.env*`, `*.env`, key and certificate files, default ssh keys, `appsettings.Production*.json`, `*.secrets.*`,
`secrets.json|yml|yaml`, `.npmrc`, `.netrc`, `.pypirc`, `.git-credentials`, `.htpasswd`, Terraform state and variables). Name
rules ignore case. What is excluded by path is not in the tree either. A large or binary file with an ordinary name is in the
tree but its content is not used; the tree reads no content.

**Delimiters.** One `<file path="...">` block per file. In content, the `<` of anything that reads as an opening or closing
`file`, `tree` or `repository` tag (any case, with white space or invisible characters inside) becomes `&lt;`. Names in
attributes and tree lines have markup, quotes, control, format and line separator characters escaped. No instruction text is
added.

**Prompt injection.** Repository text is data. The delimiters only stop it from passing as another file or as text outside the
blocks; they do not stop a model from following words inside a block. What limits the effect is the design (ADR 0009): access is
read-only, the context has no tool that writes to the repository or runs anything, and agent results are proposals that a person
reviews. The prompts of 3.6 must say that the blocks are data.

## Options considered
- A checkout and file system reads: rejected, symbolic links, filters and path names become attack surface, and branches would
  need separate working trees.
- Estimating the whole text after each part: rejected, quadratic. An estimator that counts more for a whole than for its parts
  would need it; `TokensUsed` always reports the estimate of the whole.
- A fixed tree with up to 200 entries: rejected, it takes most of a 2,000 token budget.
- Searching the content of every file: rejected, it reads the whole repository for each request.
- Stemming, substring matching or embeddings: rejected, not asked; whole words keep "log" from matching "dialog".
- Escaping all markup in content: rejected, it costs tokens and damages the code the agents read.
- Listing excluded files in the tree: rejected, see above.
- Detecting secrets by content: rejected (G7); exclusion is by name only.

## Consequences
- The same commit, link address and request give the same bytes.
- A secret in a file with an ordinary name reaches the context, and through it the model provider. Secrets belong outside the
  repository.
- Words are not stemmed: "validate" does not match `Validator`. Relevance is only as good as the words of the query.
- The provider does no access check: the port has no actor, so the caller must only ask for projects it works on.
- A sync that deletes or recreates the clone while a context is being read makes that request throw; nothing coordinates the two.

## Amendment (3.5b review 1)

- **More secret names (R1-08).** Also excluded: `secrets.*`, `credentials`, `credentials.json`, `client_secret*.json`,
  `service-account*.json`, `kubeconfig`, `.pgpass` (`.netrc` and `.git-credentials` already were) and the folders `.aws`,
  `.docker`, `.kube`, `.ssh` and `.gnupg`. `secrets.*` also leaves out a source file such as `Secrets.cs`; excluding too much
  only costs context.
