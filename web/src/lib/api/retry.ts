// Pure pre-checks of the manual retry buttons (F4, C9, C10). The server stays the authority and answers the same cases as 409.
import { COMMIT_NOT_SYNCED_TEXT, DELIVERY_IN_PROGRESS_TEXT, defaultBranchError, newRunBlocker } from "./delivery";
import type { AgentRun, AnalystQueueBlocker, Me, RefinementRound, RepositoryLink, Task } from "./types";

export const RETRY_INSTRUCTION_MAX = 4000;

const TERMINAL_RETRYABLE: ReadonlySet<AgentRun["status"]> = new Set(["Failed", "Escalated", "Cancelled"]);
const isActive = (run: Pick<AgentRun, "status">) => run.status === "Queued" || run.status === "Running";

/** True for a run the panel offers "Retry" on. */
export const isRetryableRun = (run: Pick<AgentRun, "kind" | "status">) => run.kind === "Pipeline" && TERMINAL_RETRYABLE.has(run.status);

export interface RetryContext {
  /** The task's runs, newest first (ListTaskAgentRuns). */
  runs?: readonly Pick<AgentRun, "id" | "status" | "delivery">[];
  projectArchived?: boolean;
  providerMissing?: boolean;
  /** null = no repository linked; undefined = not known. */
  repository?: (Pick<RepositoryLink, "syncStatus" | "lastSyncedAt"> & Partial<Pick<RepositoryLink, "allowAgentPush" | "defaultBranch">>) | null;
}

/** Why RetryAgentRun would be refused, in the server's order (C10); null when the button may be used. */
export function retryDisabledReason(
  run: Pick<AgentRun, "id" | "kind" | "status">,
  task: Pick<Task, "status" | "assignee" | "blocked"> & Partial<Pick<Task, "workingBranch">>,
  user: Pick<Me, "id"> | null,
  context: RetryContext = {},
): string | null {
  const runs = context.runs ?? [];
  const otherActive = runs.some((r) => r.id !== run.id && isActive(r));
  if (!user) return "Sign in to retry.";
  if (context.projectArchived) return "The project is archived.";
  if (!isRetryableRun(run)) return "Only a failed, escalated or cancelled pipeline run can be retried.";
  if (runs.length > 0 && runs[0]!.id !== run.id) {
    return otherActive ? "An agent run is already active on this task." : "A newer run exists for this task.";
  }
  if (task.assignee?.kind !== "Agent") return "The task is no longer assigned to the AI Agent.";
  if (context.providerMissing) return "No AI provider is configured. An admin can set one up in Admin · AI provider.";
  if (context.repository === null || (context.repository && !context.repository.lastSyncedAt)) {
    return "The project needs a linked repository with a successful sync.";
  }
  const { repository } = context;
  if (repository?.allowAgentPush) {
    const link = { ...repository, allowAgentPush: true, defaultBranch: repository.defaultBranch ?? "" };
    if (task.workingBranch && defaultBranchError(link, task.workingBranch)) {
      return "The working branch is the default branch. Reassign the task to the agent with another branch.";
    }
    const blocker = newRunBlocker(link, task.workingBranch, runs);
    if (blocker) return blocker === "Agents.DeliveryInProgress" ? DELIVERY_IN_PROGRESS_TEXT : COMMIT_NOT_SYNCED_TEXT;
  }
  if (task.status !== "ToDo" && task.status !== "Doing" && task.status !== "Review") {
    return "Only a task in ToDo, Doing or Review can be retried.";
  }
  if (task.blocked && !task.blocked.setByAgent) return "A person blocked this task. Clear the block first.";
  return null;
}

/**
 * Why "Run analyst again" would be refused (C9); null when it may be used.
 * DECISION: the total-rounds cap (MaxManualRounds) is not on the wire, so it is left to the server's 409 message.
 */
export function analystRetryDisabledReason(
  task: Pick<Task, "status" | "blocked">,
  rounds: readonly Pick<RefinementRound, "id">[],
  activeRun: boolean,
  availabilityReason: AnalystQueueBlocker | null = null,
): string | null {
  if (availabilityReason === "Projects.Archived") return "The project is archived.";
  if (availabilityReason === "Agents.ProviderNotConfigured") {
    return "No AI provider is configured. An admin can set one up in Admin · AI provider.";
  }
  if (task.status !== "Backlog" || task.blocked) return "Only unblocked tasks in Backlog can be refined.";
  if (activeRun) return "The analyst is already working on this task.";
  if (rounds.length === 0) return "Ask the analyst first.";
  return null;
}
