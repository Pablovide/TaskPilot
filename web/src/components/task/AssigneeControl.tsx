"use client";

import { useId, useRef, useState, type ReactNode } from "react";
import { AssigneePicker } from "@/components/common/AssigneePicker";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Button, CheckIcon, Input, cx } from "@/components/ui";
import { useHandOverToAgent, useRefinementRounds, useTaskAgentRuns, useTaskSummaries } from "@/lib/api/agents";
import { isRunActive } from "@/lib/api/analyst";
import { COMMIT_NOT_SYNCED_CODE, defaultBranchError, handoverDeliveryText, newRunBlocker, notSyncedText } from "@/lib/api/delivery";
import { handoverBlockers } from "@/lib/api/pipeline";
import type { WriteError } from "@/lib/api/problem";
import { useBranchSuggestions, useLinkedRepository, useProject } from "@/lib/api/repository";
import { useAssignTask } from "@/lib/api/taskMutations";
import type { ProjectMember, TaskWithEtag } from "@/lib/api/types";
import { revealElement } from "@/lib/sections";
import { AGENT_RUN_CANCEL_ID } from "./AgentRunPanel";
import { SyncState, useSyncRefusal } from "./SyncRefusal";
import { Textarea } from "./Textarea";
import { useWriteFeedback } from "./useWriteFeedback";

/** F6 suggestion `tp-<number>-<slug-of-title>`. */
export function suggestBranch(task: Pick<TaskWithEtag, "number" | "title">) {
  const slug = task.title
    .toLowerCase()
    .normalize("NFKD")
    .replace(/[̀-ͯ]/g, "")
    .replace(/[^a-z0-9]+/g, "-")
    .replace(/^-+|-+$/g, "")
    .slice(0, 40)
    .replace(/-+$/, "");
  return slug ? `tp-${task.number}-${slug}` : `tp-${task.number}`;
}

function AssignForm({ task, onClose }: { task: TaskWithEtag; onClose: () => void }) {
  const assign = useAssignTask(task.projectId);
  const fail = useWriteFeedback();
  const [member, setMember] = useState<ProjectMember | null>(null);
  const [error, setError] = useState<WriteError | null>(null);
  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (!member) return;
        assign.mutate(
          { taskId: task.id, etag: task.etag, body: { assignee: { kind: "Human", userId: member.id } } },
          { onSuccess: onClose, onError: (err) => setError(fail(err)) },
        );
      }}
    >
      <AssigneePicker projectId={task.projectId} value={member?.id ?? null} onChange={setMember} />
      <FormMessage message={error?.message} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={!member || assign.isPending}>
          {assign.isPending ? "Working…" : "Assign"}
        </Button>
      </DialogActions>
    </form>
  );
}

function ReassignForm({ task, currentUserId, onClose }: { task: TaskWithEtag; currentUserId: string | null; onClose: () => void }) {
  const assign = useAssignTask(task.projectId);
  const fail = useWriteFeedback();
  const [member, setMember] = useState<ProjectMember | null>(null);
  const [branch, setBranch] = useState(task.workingBranch ?? suggestBranch(task));
  const [error, setError] = useState<WriteError | null>(null);
  // G6: suggestions only. The field stays free text, because a working branch may not exist in the repository yet.
  const branches = useBranchSuggestions(task.projectId);
  const branchListId = useId();
  const ready = member !== null && branch.trim() !== "";
  const fields = error?.fieldErrors ?? {};
  const formLevel = error && !fields.assignee && !fields.workingBranch ? error.message : undefined;
  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (!member || !ready) return;
        assign.mutate(
          {
            taskId: task.id,
            etag: task.etag,
            body: {
              assignee: { kind: "Human", userId: member.id },
              workingBranch: branch.trim(),
            },
          },
          { onSuccess: onClose, onError: (err) => setError(fail(err)) },
        );
      }}
    >
      <AssigneePicker projectId={task.projectId} value={member?.id ?? null} onChange={setMember} excludeUserId={currentUserId} />
      {fields.assignee ? <p className="text-caption text-text-danger">{fields.assignee}</p> : null}
      <Input
        label="Working branch"
        value={branch}
        maxLength={255}
        onChange={(e) => setBranch(e.target.value)}
        error={fields.workingBranch}
        className="w-full"
        list={branches.length > 0 ? branchListId : undefined}
        autoComplete="off"
      />
      {branches.length > 0 ? (
        <datalist id={branchListId}>
          {branches.map((name) => (
            <option key={name} value={name} />
          ))}
        </datalist>
      ) : null}
      <FormMessage message={formLevel} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={!ready || assign.isPending}>
          {assign.isPending ? "Working…" : "Reassign"}
        </Button>
      </DialogActions>
    </form>
  );
}

/** Instruction limit of AssignTaskRequest (tasks.yaml). */
const INSTRUCTION_MAX = 4000;

/** First line of a summary body, for the "task memory" box of dialog 05. */
const headline = (body: string) => (body.split("\n").find((l) => l.trim() !== "") ?? "").trim().slice(0, 160);

/**
 * Dialog 05 agent step (P10, Figma 2:445): instruction (required, multiline), working branch (prefilled from the task or
 * `tp-<n>-<slug>`, datalist of the synced branches), the task-memory box, and the P3 pre-checks the page can already tell (archived,
 * provider, repository sync, status, blocked, active run) shown inline before submit. Submit -> 202 -> the run panel appears.
 */
function AgentForm({ task, firstAssignment, onClose }: { task: TaskWithEtag; firstAssignment: boolean; onClose: () => void }) {
  const handOver = useHandOverToAgent(task.projectId, task.id);
  const fail = useWriteFeedback();
  const project = useProject(task.projectId);
  const link = useLinkedRepository(task.projectId);
  const sync = useSyncRefusal(task.projectId, link);
  const rounds = useRefinementRounds(task.id);
  const runs = useTaskAgentRuns(task.id);
  const summaries = useTaskSummaries(task.id);
  const branches = useBranchSuggestions(task.projectId);
  const branchListId = useId();
  const blockersId = useId();
  const deliveryId = useId();
  const [instruction, setInstruction] = useState("");
  const [branch, setBranch] = useState(task.workingBranch ?? suggestBranch(task));
  const [error, setError] = useState<WriteError | null>(null);

  // DECISION: the provider check reuses the analyst availability already loaded for the task (its first blocker is the
  // provider only after "archived"); anything the page cannot tell is left to the server's 409.
  const providerMissing = rounds.data?.analyst.reason === "Agents.ProviderNotConfigured" ? true : undefined;
  const syncReason = notSyncedText(link, runs.data);
  const blockers = handoverBlockers({
    projectArchived: project.data?.archived,
    providerMissing,
    repository: link,
    delivery: newRunBlocker(link, branch, runs.data),
    notSyncedText: syncReason,
    taskStatus: task.status,
    blocked: task.blocked !== null,
    hasActiveRun: (runs.data ?? []).some((r) => isRunActive(r.status)),
  });
  const ready = instruction.trim() !== "" && branch.trim() !== "";
  const branchError = defaultBranchError(link, branch);
  const deliveryText = handoverDeliveryText(link, branch, branches);
  // A sync that waits or runs ends by itself; after a failed one the user may try again.
  const waiting = sync.refused && !link?.syncStale && (link?.syncStatus === "Queued" || link?.syncStatus === "Syncing");
  const syncBlocker = blockers.some((b) => b.code === COMMIT_NOT_SYNCED_CODE);
  const canSubmit = ready && !branchError && blockers.length === 0 && !waiting && !handOver.isPending;
  const fields = error?.fieldErrors ?? {};
  const formLevel = error && !fields.instruction && !fields.workingBranch ? error.message : undefined;
  const memory = summaries.data ?? [];
  const lastSummary = memory[0];

  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (!canSubmit) return;
        setError(null);
        sync.clear();
        handOver.mutate(
          {
            ifMatch: task.etag,
            body: {
              assignee: { kind: "Agent" },
              instruction: instruction.trim(),
              workingBranch: branch.trim(),
            },
          },
          {
            onSuccess: onClose,
            onError: (err) => {
              const failure = fail(err);
              if (!sync.record(err)) setError(failure);
            },
          },
        );
      }}
    >
      <div className="flex flex-col gap-1 rounded-lg bg-bg-subtle px-3 py-2">
        <p className="flex items-center justify-between gap-2 text-body-md-medium text-text-primary">
          Task memory
          <span className="flex items-center gap-1 text-caption-medium text-text-secondary">
            <CheckIcon className="size-3.5" />
            passed along
          </span>
        </p>
        <p className="text-caption text-text-muted">
          {memory.length === 1 ? "1 summary" : `${memory.length} summaries`}
          {lastSummary ? ` · last: “${headline(lastSummary.body)}”` : ""} · {task.reassignments.length} hand-over
          {task.reassignments.length === 1 ? "" : "s"}. Description, comments and history are passed along automatically.
        </p>
      </div>

      {blockers.length > 0 ? (
        <div id={blockersId} role="status" aria-live="polite" className="flex flex-col gap-1 rounded-md bg-bg-warning-subtle px-3 py-2">
          <p className="text-body-md-medium text-text-warning">The agent cannot take this task yet:</p>
          <ul className="flex list-disc flex-col gap-0.5 pl-5 text-body-md text-text-warning">
            {blockers.map((b) => (
              <li key={b.code}>{b.text}</li>
            ))}
          </ul>
        </div>
      ) : null}

      <Textarea
        label="Instruction for the AI Agent"
        hint="Required. What should the agent do? Scope, files, acceptance criteria, constraints."
        rows={5}
        value={instruction}
        maxLength={INSTRUCTION_MAX}
        onChange={(e) => setInstruction(e.target.value)}
        error={fields.instruction}
      />
      <Input
        label="Working branch"
        hint={
          link?.allowAgentPush
            ? "The agent's commit goes to this branch. It is created if it does not exist."
            : "Metadata for the person who applies the patch; nothing is written to Git."
        }
        value={branch}
        maxLength={255}
        onChange={(e) => setBranch(e.target.value)}
        error={branchError ?? fields.workingBranch}
        className="w-full"
        list={branches.length > 0 ? branchListId : undefined}
        autoComplete="off"
      />
      {branches.length > 0 ? (
        <datalist id={branchListId}>
          {branches.map((name) => (
            <option key={name} value={name} />
          ))}
        </datalist>
      ) : null}
      {deliveryText.length > 0 ? (
        <div id={deliveryId} className="break-words rounded-md bg-bg-subtle px-3 py-2 text-body-md text-text-secondary">
          {deliveryText.map((line) => (
            <p key={line}>{line}</p>
          ))}
        </div>
      ) : null}
      {link && (sync.refused || syncBlocker) ? <SyncState link={link} projectId={task.projectId} reason={syncBlocker ? undefined : syncReason} /> : null}
      <FormMessage message={formLevel} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button
          type="submit"
          aria-disabled={canSubmit ? undefined : true}
          aria-describedby={blockers.length > 0 ? blockersId : deliveryText.length > 0 ? deliveryId : undefined}
          disabled={!ready || handOver.isPending}
        >
          {handOver.isPending ? "Working…" : firstAssignment ? "Assign to AI Agent" : "Reassign to AI Agent"}
        </Button>
      </DialogActions>
    </form>
  );
}

type Target = "human" | "agent";

/** Figma 2:445 "NEW ASSIGNEE" segmented control, as a native radio group (arrow keys move between options). */
function TargetSwitch({ value, onChange }: { value: Target; onChange: (t: Target) => void }) {
  const legendId = useId();
  return (
    <fieldset aria-labelledby={legendId} className="flex flex-col gap-1">
      <legend id={legendId} className="text-overline uppercase text-text-muted">
        New assignee
      </legend>
      <div className="inline-flex w-fit gap-0.5 rounded-md bg-bg-muted p-0.5">
        {(["human", "agent"] as const).map((t) => (
          <label
            key={t}
            className={cx(
              "cursor-pointer rounded-sm px-3.5 py-1.5 text-body-md has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-border-focus",
              value === t ? "bg-bg-surface text-body-md-medium text-text-primary shadow-sm" : "text-text-muted",
            )}
          >
            <input
              type="radio"
              name="assignee-target"
              value={t}
              checked={value === t}
              onChange={() => onChange(t)}
              className="sr-only"
            />
            {t === "human" ? "Human" : "AI Agent"}
          </label>
        ))}
      </div>
    </fieldset>
  );
}

/**
 * F6 / C10 / P10 assignee area: current assignee plus one action button.
 * Unassigned -> "Assign" (Human: picker; AI Agent: the agent step, a first assignment); human -> "Reassign" (Human: picker,
 * working branch; AI Agent: the agent step); agent -> "Reassign" to a human, disabled while a run is active with
 * "Cancel the agent run first" and a link that focuses the run panel's Cancel button (P3: no run is cancelled implicitly).
 */
export function AssigneeControl({ task, person }: { task: TaskWithEtag; person: ReactNode }) {
  // DECISION (lead, WS3 assign-dialog-stays-open): the dialog's mode is fixed when it opens. Deriving it from the live task swapped
  // AssignForm for ReassignForm as soon as the assign response landed in the cache, which unmounted the form and dropped its
  // mutate-level onSuccess, so the dialog stayed open as "Reassign".
  const [mode, setMode] = useState<"assign" | "reassign" | null>(null);
  const [target, setTarget] = useState<Target>("human");
  // DECISION (lead, 3.8 WS5b D2): whether the task was agent-assigned is also fixed when the dialog opens. Reading it from the live
  // task flipped agentTarget to false as soon as the hand-over response put the agent in the cache, which unmounted AgentForm before
  // its onClose ran, so the dialog stayed open (same pattern as the mode above).
  const [openedOnAgent, setOpenedOnAgent] = useState(false);
  const open = mode !== null;
  const close = () => setMode(null);
  const opener = useRef<HTMLButtonElement>(null);
  const runs = useTaskAgentRuns(task.id);
  const noteId = useId();
  const assignee = task.assignee;
  const isAgent = assignee?.kind === "Agent";
  const runActive = (runs.data ?? []).some((r) => isRunActive(r.status));
  const locked = isAgent && runActive;
  const agentTarget = target === "agent" && !openedOnAgent;
  const pushes = useLinkedRepository(task.projectId, open && agentTarget)?.allowAgentPush === true;
  return (
    <>
      <div className="flex items-center justify-between gap-2">
        {person}
        <Button
          ref={opener}
          variant="secondary"
          aria-disabled={locked ? true : undefined}
          aria-describedby={locked ? noteId : undefined}
          onClick={() => {
            if (locked) return;
            setTarget("human");
            setOpenedOnAgent(isAgent);
            setMode(assignee ? "reassign" : "assign");
          }}
        >
          {assignee ? "Reassign" : "Assign"}
        </Button>
      </div>
      {locked ? (
        <p id={noteId} className="text-caption text-text-muted">
          Cancel the agent run first.{" "}
          <a
            href={`#${AGENT_RUN_CANCEL_ID}`}
            className="focus-ring text-text-brand underline"
            onClick={(e) => {
              e.preventDefault();
              revealElement("agent-run", AGENT_RUN_CANCEL_ID); // expands the section first (F1)
            }}
          >
            Go to Cancel run
          </a>
        </p>
      ) : null}
      <Dialog
        open={open}
        onClose={close}
        title={mode === "reassign" ? `Reassign ${task.key}` : `Assign ${task.key}`}
        description={
          agentTarget
            ? pushes
              ? "Hand this task to the AI Agent. It plans, edits and reviews a change and delivers it; a human reviews the result."
              : "Hand this task to the AI Agent. It plans, edits and reviews a change proposal; a human applies it."
            : mode === "reassign"
              ? "Hand this task to another project member."
              : "Choose the project member who takes this task."
        }
        returnFocusRef={opener}
      >
        {!openedOnAgent ? <TargetSwitch value={target} onChange={setTarget} /> : null}
        {agentTarget ? (
          <AgentForm task={task} firstAssignment={mode === "assign"} onClose={close} />
        ) : mode === "reassign" ? (
          <ReassignForm task={task} currentUserId={assignee?.userId ?? null} onClose={close} />
        ) : (
          <AssignForm task={task} onClose={close} />
        )}
      </Dialog>
    </>
  );
}
