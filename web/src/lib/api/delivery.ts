// Pure helpers of the delivery to Git (G2, G3, G7, G8, C6, C9, C12, ADR 0164). No React, no DOM, never throws: unit-tested in
// e2e/logic.spec.ts. Every text about a delivery lives here.

import type { AgentDeliveryFailure, AgentRun, AgentRunDelivery, RepositoryLink } from "./types";

/** Poll interval of a run whose delivery has work to do, the same as for an active run. */
export const DELIVERY_POLL_MS = 2000;

/**
 * DECISION: the server's staleness limit is configuration and is not on the wire. This is above the longest one it accepts
 * (two operations of 600 s, a sync of 1500 s, 60 s for the pull request, 120 s margin), so a retry offered here is never "in progress".
 */
export const DELIVERY_STALE_MS = 50 * 60_000;

// ---- Failure codes (C12): what happened and what the user can do next ----

export const DELIVERY_FAILURE_TEXT: Record<AgentDeliveryFailure, string> = {
  BranchMoved: "The branch changed while the agent was working. Run the agent again.",
  PushNotAllowed:
    "Agents may not push to the linked repository. Check the repository, its token and “Allow agents to push” in the project settings, then retry. If the address of the repository changed, run the agent again.",
  DefaultBranchRefused: "The working branch is the default branch, and agents never push to it. Run the agent again on another branch.",
  CiFileRefused: "The change edits a CI file, which agents cannot push. Download the patch and apply it yourself, or run the agent again without that file.",
  BaseNotAvailable: "The commit the agent started from is no longer available. Run the agent again.",
  PatchMismatch: "The commit would differ from the reviewed patch, so it was not pushed. Run the agent again, or download the patch and apply it yourself.",
  AuthenticationFailed: "The repository did not accept the stored token. Enter a valid token in the project settings, then retry.",
  PermissionDenied: "The stored token may not push. Give it write permission or replace it in the project settings, then retry.",
  RepositoryNotFound: "The repository was not found. Check its URL and the access of the token in the project settings, then retry.",
  HostNotAllowed: "This installation does not allow the host of the repository. Ask an administrator to allow it, then retry.",
  PushRejected: "The repository rejected the push. Check its branch protection and push rules for this branch, then retry.",
  RepositoryTooLarge: "The repository is larger than this installation allows. Download the patch and apply it yourself, or ask an administrator.",
  NetworkError: "The repository could not be reached. Wait a moment, then retry.",
  TimedOut: "The repository took too long to answer. Wait a moment, then retry.",
  PullRequestPermissionDenied:
    "The stored token may not open pull requests. Give it that permission or replace it in the project settings, then retry.",
  PullRequestRejected: "The host refused the pull request. Open it yourself from the pushed branch, or retry.",
  RateLimited: "The host is limiting requests. Wait a few minutes, then retry.",
  PullRequestUnavailable: "The pull request service did not answer correctly. Wait a moment, then retry.",
  Interrupted: "The delivery was interrupted too many times. Retry it.",
  Unexpected: "Something unexpected went wrong. Retry, or download the patch and apply it yourself.",
};

/** For a code this version does not know. */
export const GENERIC_FAILURE_TEXT = "The delivery stopped for a reason this page does not know. Reload the page, or download the patch and apply it yourself.";

export const deliveryFailureText = (code: unknown): string =>
  typeof code === "string" && Object.hasOwn(DELIVERY_FAILURE_TEXT, code) ? DELIVERY_FAILURE_TEXT[code as AgentDeliveryFailure] : GENERIC_FAILURE_TEXT;

// ---- State of a delivery ----

type DeliveryState = Pick<AgentRunDelivery, "status" | "failureCode">;

/** An attempt has work to do: Pending, or Pushed without a failure code (`AgentDelivery.IsOpen`). */
export const isDeliveryOpen = (delivery: DeliveryState | null | undefined): boolean =>
  !!delivery && !delivery.failureCode && (delivery.status === "Pending" || delivery.status === "Pushed");

/** `refetchInterval` of a run for its delivery: false for none, a final state and an unknown one. */
export const deliveryPollInterval = (delivery: DeliveryState | null | undefined): number | false =>
  isDeliveryOpen(delivery) ? DELIVERY_POLL_MS : false;

function isStale(delivery: Pick<AgentRunDelivery, "updatedAt">, now: number): boolean {
  const updated = new Date(delivery.updatedAt).getTime();
  return !Number.isNaN(updated) && now - updated > DELIVERY_STALE_MS;
}

/** "Retry delivery" is offered for Failed, Pushed with a failure, and an open delivery that nothing moves any more (C9). */
export function canRetryDelivery(delivery: Pick<AgentRunDelivery, "status" | "failureCode" | "updatedAt"> | null | undefined, now: number = Date.now()): boolean {
  if (!delivery) return false;
  if (delivery.status === "Failed" || (delivery.status === "Pushed" && !!delivery.failureCode)) return true;
  return isDeliveryOpen(delivery) && isStale(delivery, now);
}

export interface DeliveryRetryContext {
  projectArchived?: boolean;
  /** null = no repository linked; undefined = not known. */
  repository?: Pick<RepositoryLink, "allowAgentPush"> | null;
  hasActiveRun?: boolean;
}

/** Why RetryAgentRunDelivery would be refused, in the server's order (C9); null when the button may be used. */
export function deliveryRetryDisabledReason(context: DeliveryRetryContext): string | null {
  if (context.projectArchived) return "The project is archived.";
  if (context.repository === null || context.repository?.allowAgentPush === false) return "Allow agents to push in the project settings first.";
  if (context.hasActiveRun) return "An agent run is active on this task.";
  return null;
}

/** The server sends the commit only once it is on the remote. */
export const hasPushedCommit = (delivery: Pick<AgentRunDelivery, "commitSha"> | null | undefined): boolean => !!delivery?.commitSha;

/** "Run the agent again" for a succeeded run: it has no Retry, and the dialog offers the agent only for a task a person has. */
export const RUN_AGAIN_STEPS = "Move the task to Doing, reassign it to a person, then hand it over to the agent again.";
export const COMMIT_MAY_HAVE_ARRIVED = "The commit may have arrived in the repository: “Retry delivery” finds out.";

const LOST_ANSWER_CODES: ReadonlySet<unknown> = new Set<AgentDeliveryFailure>(["TimedOut", "NetworkError", "Interrupted"]);

/**
 * No claim that nothing arrived: a retry after a lost answer can fail for another reason, and the API does not send an unconfirmed commit.
 */
export const NO_CONFIRMED_COMMIT = "TaskPilot has not confirmed a pushed commit. Check the branch before you apply the patch yourself.";

/** Failed without an answer: the server knows no pushed commit, but the repository may have it (CB-2). */
export const mayHavePushedCommit = (delivery: Pick<AgentRunDelivery, "commitSha" | "status" | "failureCode">): boolean =>
  delivery.status === "Failed" && !hasPushedCommit(delivery) && LOST_ANSWER_CODES.has(delivery.failureCode);

/**
 * The run whose delivery is shown beside the newest pipeline run when that one has none (CB-6): the newest delivery of the task, the
 * only one the server retries. `runs` is newest first.
 */
export function earlierDeliveryRun<T extends Pick<AgentRun, "id" | "delivery">>(runs: readonly T[] | undefined, newest: Pick<AgentRun, "id" | "delivery"> | null): T | null {
  if (!newest || newest.delivery) return null;
  return runs?.find((r) => r.id !== newest.id && r.delivery) ?? null;
}

export interface DeliveryView {
  label: string;
  tone: "neutral" | "agent" | "success" | "warning" | "danger";
  text: string;
}

/** The delivery line of the run panel and of the proposal. `earlierRun`: a newer run exists, so the steps to run again do not apply. */
export function describeDelivery(
  delivery: Pick<AgentRunDelivery, "status" | "failureCode" | "commitSha" | "pullRequestNumber" | "pullRequestUrl">,
  earlierRun = false,
): DeliveryView {
  switch (delivery.status) {
    case "Pending":
      return { label: "Delivering", tone: "agent", text: "Pushing the commit to the repository." };
    case "Pushed":
      return delivery.failureCode
        ? { label: "Pushed", tone: "warning", text: `Pushed. The pull request could not be created. ${deliveryFailureText(delivery.failureCode)}` }
        : { label: "Pushed", tone: "agent", text: "Pushed. The pull request is being created." };
    case "Delivered":
      return delivery.pullRequestNumber || delivery.pullRequestUrl
        ? { label: "Delivered", tone: "success", text: "Review and merge the change in the pull request." }
        : { label: "Delivered", tone: "success", text: "Pushed. TaskPilot cannot open pull requests on this host: open one there." };
    case "Conflict":
      return { label: "Conflict", tone: "warning", text: `${deliveryFailureText(delivery.failureCode ?? "BranchMoved")}${earlierRun ? "" : ` ${RUN_AGAIN_STEPS}`}` };
    case "Failed":
      return { label: "Failed", tone: "danger", text: `${deliveryFailureText(delivery.failureCode)}${mayHavePushedCommit(delivery) ? ` ${COMMIT_MAY_HAVE_ARRIVED}` : ""}` };
    default:
      return { label: "Unknown", tone: "neutral", text: "This page does not know the state of the delivery. Reload the page." };
  }
}

/** First sentence of the proposal: who brings the patch to the repository. Without a delivery it is the sentence of every earlier version. */
export function proposalNote(delivery: Pick<AgentRunDelivery, "commitSha" | "status" | "failureCode"> | null | undefined): string {
  if (!delivery) return "Applying the patch to the repository is done by a human.";
  if (hasPushedCommit(delivery)) return "The agent pushed this change. The patch stays available as a download.";
  if (mayHavePushedCommit(delivery)) return `${COMMIT_MAY_HAVE_ARRIVED} The patch stays available as a download.`;
  return isDeliveryOpen(delivery) ? "The agent is delivering this change to the repository." : NO_CONFIRMED_COMMIT;
}

export const shortCommit = (sha: string) => sha.slice(0, 7);

// ---- Pull request link ----

/** Host (with a port that is not 443) of the linked repository; undefined while the link is unknown. */
export function repositoryHost(link: Pick<RepositoryLink, "url"> | null | undefined): string | undefined {
  try {
    return link ? new URL(link.url).host || undefined : undefined;
  } catch {
    return undefined;
  }
}

/** The address to link to, or undefined (show text): https only, no user information, on the host of the linked repository. */
export function pullRequestHref(url: unknown, host: string | undefined): string | undefined {
  if (typeof url !== "string" || !host || !/^https:\/\//i.test(url)) return undefined;
  try {
    const parsed = new URL(url);
    return parsed.protocol === "https:" && parsed.host === host && !parsed.username && !parsed.password ? parsed.href : undefined;
  } catch {
    return undefined;
  }
}

/** "Pull request #12"; without a valid number "Pull request". */
export const pullRequestLabel = (number: unknown): string =>
  typeof number === "number" && Number.isInteger(number) && number > 0 ? `Pull request #${number}` : "Pull request";

/** The chip of a board card: only in Review (G8) and only for a pull request. `name` is what a screen reader says. */
export function pullRequestChip(
  task: { key: string; status: string; delivery?: { pullRequestNumber: number | null; pullRequestUrl: string | null } | null },
  host: string | undefined,
): { label: string; name: string; href: string | undefined } | undefined {
  if (task.status !== "Review" || !task.delivery?.pullRequestNumber) return undefined;
  const label = pullRequestLabel(task.delivery.pullRequestNumber);
  return { label, name: `${label} of ${task.key}, opens in a new tab`, href: pullRequestHref(task.delivery.pullRequestUrl, host) };
}

// ---- Settings switch ----

export const AGENT_PUSH_HELP = "Agents push one commit per run to the working branch of the task and open a pull request. They never push to the default branch and never merge.";
export const AGENT_PUSH_CI_WARNING = "The repository's own CI may run on the push and execute code that nobody has reviewed yet.";
export const AGENT_PUSH_ADDRESS_NOTE = "Use the repository's current address: an old one that redirects can be synced but not pushed to.";

const PUSH_PERMISSIONS: Record<string, string> = {
  "github.com": "On GitHub the token needs the permissions Contents (write) and Pull requests (write). Use a fine-grained token.",
  "gitlab.com": "On GitLab the token needs the scopes api and write_repository.",
  "bitbucket.org": "On Bitbucket use a repository access token with the scopes repository:write and pullrequest:write.",
};

/** Only these hosts have a pull request adapter (G5). */
export const supportsPullRequests = (host: string | undefined): boolean => !!host && Object.hasOwn(PUSH_PERMISSIONS, host);

/** The permissions the token needs on this host. */
export function pushPermissionHelp(host: string | undefined): string {
  if (!host) return "The token needs permission to write to the repository and to open pull requests.";
  if (supportsPullRequests(host)) return PUSH_PERMISSIONS[host]!;
  return `The token needs permission to write to the repository. TaskPilot cannot open pull requests on ${host}, so it only pushes the branch.`;
}

/** Repository addresses compared as the server compares them (scheme and host in any case, default port dropped). */
export function isSameRepositoryUrl(a: string, b: string): boolean {
  try {
    return new URL(a.trim()).href === new URL(b.trim()).href;
  } catch {
    return a.trim() === b.trim();
  }
}

export interface AgentPushInput {
  /** The stored link; null in the form that creates one. */
  link: Pick<RepositoryLink, "url" | "hasCredentials" | "allowAgentPush"> | null;
  url: string;
  token: string;
  removeToken: boolean;
  /** Where the switch was left by the user. */
  wanted: boolean;
}

/**
 * What the switch shows: `disabledReason` set = off and disabled, which is what the server does with the same request (a new URL and
 * a removed token turn agent push off, and it needs a token).
 * DECISION: a token typed in the same form counts, because the server stores it with the switch.
 */
export function agentPushSwitch(input: AgentPushInput): { checked: boolean; disabledReason?: string } {
  const off = (disabledReason: string) => ({ checked: false, disabledReason });
  if (input.link && !isSameRepositoryUrl(input.url, input.link.url)) {
    return off("Another repository URL turns this off. Save the new URL first, then allow pushing.");
  }
  if (input.link?.hasCredentials && input.removeToken) return off("Without a token agents cannot push, so removing it turns this off.");
  if (!input.link?.hasCredentials && input.token.trim() === "") return off("Agents can only push with a stored token. Enter an access token first.");
  return { checked: input.wanted };
}

/** The request field: sent only when it changes something, so a request without it is the one of before. */
export function agentPushRequest(input: AgentPushInput): { allowAgentPush?: boolean } {
  const { checked } = agentPushSwitch(input);
  return checked === (input.link?.allowAgentPush ?? false) ? {} : { allowAgentPush: checked };
}

// ---- Hand-over and run retry (G2, G3, C6) ----

type PushLink = Pick<RepositoryLink, "url" | "defaultBranch" | "allowAgentPush">;

export const DEFAULT_BRANCH_REFUSED = "The agent never pushes to the default branch. Choose another working branch.";

/** The refusal of the default branch, compared exactly; undefined with push off or an unknown link. */
export const defaultBranchError = (link: Pick<RepositoryLink, "defaultBranch" | "allowAgentPush"> | null | undefined, branch: string | null | undefined): string | undefined =>
  link?.allowAgentPush && branch?.trim() === link.defaultBranch ? DEFAULT_BRANCH_REFUSED : undefined;

/** What will happen with the agent's change (G2, G3); nothing while the link is unknown, the branch is empty or it is refused. */
export function handoverDeliveryText(link: PushLink | null | undefined, branch: string, syncedBranches: readonly string[]): string[] {
  const name = branch.trim();
  if (!link) return [];
  if (!link.allowAgentPush) return ["Changes stay in TaskPilot as a patch."];
  if (name === "" || defaultBranchError(link, name)) return [];
  const host = repositoryHost(link);
  const push = supportsPullRequests(host)
    ? `Changes will be pushed to ${name} and a pull request will be opened.`
    : `Changes will be pushed to ${name}. TaskPilot cannot open pull requests on ${host ?? "this host"}.`;
  return syncedBranches.includes(name) ? [push, "The agent will add commits to this existing branch."] : [push];
}

export const DELIVERY_IN_PROGRESS_TEXT = "The changes of the last agent run are still being delivered. Wait until the delivery ends.";
export const COMMIT_NOT_SYNCED_TEXT = "The repository is syncing the last agent commit.";
/** The same refusal after a Conflict: the commits it waits for are not the agent's (CB-1). */
export const CONFLICT_NOT_SYNCED_TEXT = "The repository is syncing the latest changes of the branch.";
export const COMMIT_NOT_SYNCED_CODE = "Agents.DeliveredCommitNotSynced";

export type NewRunBlockerCode = "Agents.DeliveryInProgress" | typeof COMMIT_NOT_SYNCED_CODE;

type SyncedLink = Pick<RepositoryLink, "lastSyncedAt">;
type RunDeliveries = readonly Pick<AgentRun, "delivery">[] | undefined;

const changedAfterSync = (delivery: AgentRunDelivery, link: SyncedLink): boolean =>
  new Date(delivery.updatedAt).getTime() > (link.lastSyncedAt ? new Date(link.lastSyncedAt).getTime() : 0);

/** The task's newest delivery when it ended as a Conflict that no sync has followed yet. `runs` is newest first. */
function unsyncedConflict(link: SyncedLink, runs: RunDeliveries): AgentRunDelivery | undefined {
  const latest = runs?.find((r) => r.delivery)?.delivery;
  return latest?.status === "Conflict" && changedAfterSync(latest, link) ? latest : undefined;
}

/** Why `Agents.DeliveredCommitNotSynced` refuses: the sync after a Conflict, or the one after a push. */
export const notSyncedText = (link: SyncedLink | null | undefined, runs: RunDeliveries): string =>
  link && unsyncedConflict(link, runs) ? CONFLICT_NOT_SYNCED_TEXT : COMMIT_NOT_SYNCED_TEXT;

/**
 * C6 for a new run on `branch`, as far as the page can tell; the server answers the same codes as 409.
 * DECISION: the push time is not on the wire and `updatedAt` can be later (the pull request came after the sync). So the second
 * check only answers while a sync is queued or running, which always ends; other cases are left to the server's 409.
 */
export function newRunBlocker(
  link: Pick<RepositoryLink, "allowAgentPush" | "syncStatus" | "lastSyncedAt"> | null | undefined,
  branch: string | null | undefined,
  /** The task's runs, newest first. */
  runs: RunDeliveries,
  now: number = Date.now(),
): NewRunBlockerCode | null {
  if (!link?.allowAgentPush) return null;
  const deliveries = (runs ?? []).flatMap((r) => (r.delivery ? [r.delivery] : []));
  const latest = deliveries[0];
  if (latest && isDeliveryOpen(latest) && !isStale(latest, now)) return "Agents.DeliveryInProgress";
  if (link.syncStatus !== "Queued" && link.syncStatus !== "Syncing") return null;
  const name = branch?.trim();
  const conflict = unsyncedConflict(link, runs);
  const unsynced = deliveries.some((d) => (hasPushedCommit(d) || d === conflict) && d.branch === name && changedAfterSync(d, link));
  return unsynced ? COMMIT_NOT_SYNCED_CODE : null;
}

/** The state of the sync a refused hand-over waits for. */
export function describeSyncState(link: Pick<RepositoryLink, "syncStatus" | "syncStale" | "lastSyncError">): string {
  if (link.syncStale) return "The sync is taking longer than expected. Select “Sync now” in the project settings.";
  switch (link.syncStatus) {
    case "Queued":
      return "Sync state: queued. This updates by itself.";
    case "Syncing":
      return "Sync state: syncing. This updates by itself.";
    case "Failed":
      return `Sync state: failed.${link.lastSyncError ? ` ${link.lastSyncError}` : ""} Select “Sync now” in the project settings.`;
    case "Succeeded":
      return "Sync state: succeeded. Try again.";
    default:
      return "Sync state: not synced. Select “Sync now” in the project settings.";
  }
}
