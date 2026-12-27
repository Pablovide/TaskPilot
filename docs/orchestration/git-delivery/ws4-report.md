# WS4 report: web

## Summary

The web part of G8 is complete: settings switch, delivery line with retry, pull request links and chip, hand-over texts and refusals, and the
two timeline lines. It was checked against **mocked answers only**: the API does not create deliveries or answer the retry until WS3 is in.

## Files

- New: `web/src/lib/api/delivery.ts` (all texts and rules, pure), `components/common/PullRequestLink.tsx`, `components/board/PullRequestChip.tsx`,
  `components/task/DeliveryLine.tsx`, `components/task/SyncRefusal.tsx`.
- Changed in `web/src`: `lib/activity.ts`; `lib/api/{types,agents,repository,pipeline,retry}.ts`; `components/board/{Board,BoardColumn,BoardCard}.tsx`;
  `components/settings/{RepositoryForm,RepositorySection,LinkedRepository}.tsx`;
  `components/task/{AgentRunPanel,ProposalView,RetryRun,AssigneeControl,ActivityTimeline}.tsx`; the task page (one prop).
- `web/e2e/logic.spec.ts`, `docs/design/components.md`, this report.

## Decisions implemented

G8 in full; the web side of G2, G3 and G7; C6, C9 and C12.

## Tests added (`logic.spec.ts`, "delivery to Git")

- `delivery line for each status`; `delivery line for the failure <code>` (15 push codes);
  `delivery line for a pushed commit with the failure <code>` (6 codes); `every failure code has its own text`;
  `an unknown failure code and an unknown status get a general sentence, no retry and no polling`
- `the retry button is offered for Failed, Pushed with a failure and a lost delivery only`;
  `the retry button is disabled with the server's reasons in its order`
- `polling goes on while an attempt has work to do and stops on every final state`; `git apply is shown only without a pushed commit`
- `a pull request is a link only over https on the host of the linked repository` (http, other host, port, user information, `javascript:`);
  `the card chip names the pull request and its task, in Review only`
- `hand-over sentence with push on, push off and an unknown repository`; `hand-over to an existing branch says that commits are added to it`;
  `hand-over to the default branch is refused only with push on, compared exactly`
- `a new run waits for the delivery and for the sync of the last agent commit, with push on only`;
  `a run retry gives the same reasons with push on and none of them with push off`; `the syncing refusal shows the state of the sync`
- `settings help names the token permissions of the host and the CI warning`;
  `the settings switch follows the API: off without a token, with a new URL and with a removed token`
- `timeline sentences of the two delivery entries`

No existing case was changed. `all 23 ActivityTypes have a case` therefore still counts 23; the two new types have the test above.

## ADRs

None, as the brief says.

## Verification

From `web/`.

| Command | Result |
|---|---|
| `npm ci` | installed, lockfile unchanged |
| `npm run lint` | 0 errors, 0 warnings |
| `npm run typecheck` | 0 errors |
| `npm run build` | succeeded |
| `playwright test logic.spec.ts` with a throwaway config without the stack login | 210 passed |
| grep for raw colours and arbitrary values in the touched components | 0 hits |
| browser check, below | 52 of 52 checks passed (26 per width) |

**Browser check.** Production build, Chromium, mocked API, at 1440 and 1280 (throwaway script, removed). Seen at both widths:
- Settings: the switch with the GitHub permissions and the CI warning; off and disabled after "Remove token"; turning it off sends
  `allowAgentPush: false` and no token.
- Task: the delivery line in panel and proposal, link attributes, no `git apply` after a push, the timeline link. No more requests after
  Delivered. "Retry delivery" goes from Pushed with a failure to Delivered. Conflict has no retry button. Push off shows no delivery line.
- Card: pressing and dragging on the chip starts no drag; click and Enter open the pull request and the board stays; the rest of the card still
  drags. At 1280 the chip and "Move to…" take two rows.
- Dialog: both sentences; `main` refused; a 409 for the sync shows its state, disables the submit and clears after the sync.
- No horizontal overflow and no page error. The only console errors were the two provoked 409s.

**Not run:** the other Playwright specs (they need the compose stack), `dotnet` commands (nothing under `src/` changed), a real API, a screen
reader, touch input.

## DECISION items

- **Push off, dialog.** G2 wants "Changes stay in TaskPilot as a patch" and the brief wants every screen as before. The sentence is added; the rest
  of the dialog is unchanged.
- **Switch without a stored token.** A token typed in the same form enables it, because the server stores both together.
- **`allowAgentPush` is sent only when it changes**, so other requests are the same as before.
- **"Syncing the last agent commit" before submitting.** The push time is not in the API and `updatedAt` can be later than the sync. The page
  refuses by itself only while a sync is queued or running; otherwise it shows the server's 409.
- **Lost delivery.** The staleness limit is not in the API. The page offers the retry after 45 minutes, above the longest limit the options allow
  (43). With the default options the server accepts it from 14 minutes on.
- **Chip only in Review**, as G8 says; a card in Done has none.
- **Unknown repository host** (loading or no longer linked): the pull request is text, not a link.
- The board asks for the repository link once, and only when a card in Review has a pull request.
- The unlinked state now says "TaskPilot only clones it, unless you allow agents to push."
- The settings help also says that an old address that redirects cannot be pushed to (request of the spike report).

## Review fixes

Findings of `review-correctness.md`, after a local merge of `feat/git-delivery` (`a23a469`). Web only.

- **CB-1.** The Conflict line keeps the sentence of G8 and adds: "Move the task to Doing, reassign it to a person, then hand it over to the
  agent again." While the sync after the conflict is queued or running, the dialog and "Retry" refuse with "The repository is syncing the
  latest changes of the branch." and show its state, before submitting and after the server's 409.
- **CB-2.** For Failed with `TimedOut`, `NetworkError` or `Interrupted`, line and proposal say "The commit may have arrived in the repository:
  “Retry delivery” finds out." "Download patch" and the `git apply` command stay.
- **CB-6.** When the newest pipeline run has no delivery, the panel shows the newest delivery of the task, with "Earlier run, started <time>"
  and its own "Retry delivery". That run is polled, so the retry is followed to its end.
- **CB-11.** Accepted, no change.

Decisions:
- "Reassign it to a person" is part of the CB-1 text because the task stays with the agent after a succeeded run, and the dialog offers the agent
  only for a task that a person has. The steps are left out for an earlier run: there the newest run has its own way on.
- The page refuses by itself after a Conflict only on the same branch, and leaves another branch to the server. The API contract does not say
  which one the server compares. The text of the 409 is right in both cases.

Tests added: `CB-1: after a conflict a new run waits for the sync, and the reason does not name an agent commit`; `CB-2: without an answer of the
repository nothing claims that there is no pushed commit`; `CB-6: the newest delivery of the task is shown when the newest run has none`.
Three existing cases changed, because they expected the old texts: `delivery line for each status`, `delivery line for the failure <code>` (the
three codes of CB-2) and `git apply is shown only without a pushed commit` (now with `PermissionDenied`).

| Command | Result |
|---|---|
| `npm run typecheck` | 0 errors |
| `npm run lint` | 0 errors, 0 warnings |
| `npm run build` | succeeded |
| `logic.spec.ts`, throwaway config without the stack login | 196 passed |
| browser check, production build, mocked API, 1440 and 1280 (throwaway script, removed) | 30 of 30 passed, no page error; the only console errors were two provoked 409s |

**Not run:** the Playwright specs that need the stack, and the new server behaviour of CB-1, which another worker writes at the same time.

Known limit: the page has no patch download for an earlier run, although some failure texts name it. The API has the patch
(`DownloadAgentRunProposalPatch`); a button on that line would be a small addition.

## Requests outside owned files

- WS5: remove the manual sync from the conflict test in `api-delivery.spec.ts` (CB-1). By reading, the text checks of `delivery-ui.spec.ts` still match.

- WS5: when both sections are open, a task shows "Delivery" and "Retry delivery" twice. Scope locators to the region "Agent run" or
  "Change proposal".
- WS2: confirm the Bitbucket help text (repository access token, `repository:write`, `pullrequest:write`). If a personal API token cannot be used, the
  text in `PUSH_PERMISSIONS` can say so.
- WS3: list responses of `ListTaskAgentRuns` need `delivery` too; the checks of the dialog read it there.
- Optional, API: `pushedAt` and `stale` on `delivery` would replace the two approximations above.
