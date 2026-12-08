"use client";

import { useRef, useState } from "react";
import { CollapsibleSection } from "@/components/common/CollapsibleSection";
import { Avatar, Badge, Button, cx } from "@/components/ui";
import { formatAbsoluteTime, formatDateUtc } from "@/lib/activity";
import { useTaskSummaries } from "@/lib/api/agents";
import { SUMMARY_OUTCOME_TONE } from "@/lib/api/pipeline";
import { useAllProjectMembers } from "@/lib/api/repository";
import type { Actor, TaskSummary, TaskWithEtag } from "@/lib/api/types";
import { sectionDefaults } from "@/lib/sections";
import { initialsOf } from "@/lib/auth/AuthProvider";
import { AddNoteDialog } from "./AddNoteDialog";

/** Actor -> display name: "AI Agent", the member's name, or a generic "Teammate" (the account is gone or unknown). */
function useActorName(projectId: string) {
  const members = useAllProjectMembers(projectId);
  const names = new Map((members.data ?? []).map((m) => [m.id, m.displayName]));
  return (actor: Actor) => (actor.kind === "Agent" ? "AI Agent" : ((actor.userId && names.get(actor.userId)) ?? "Teammate"));
}

function SummaryItem({ summary, name }: { summary: TaskSummary; name: string }) {
  const agent = summary.author.kind === "Agent";
  return (
    <li
      className={cx(
        "flex gap-3 rounded-lg border p-3",
        agent ? "border-border-agent bg-bg-agent-subtle" : "border-border-default bg-bg-surface",
      )}
    >
      <Avatar kind={agent ? "agent" : "human"} initials={agent ? undefined : initialsOf(name)} label={name} />
      <div className="flex min-w-0 flex-1 flex-col gap-1">
        <p className="flex flex-wrap items-center gap-2 text-body-md">
          <span className={cx("text-body-md-medium", agent ? "text-text-agent" : "text-text-primary")}>{name}</span>
          <Badge tone={SUMMARY_OUTCOME_TONE[summary.outcome] ?? "neutral"}>{summary.outcome}</Badge>
          <span className="text-caption text-text-muted">{agent && summary.runId ? "run summary · " : "note · "}</span>
          <time dateTime={summary.at} title={formatAbsoluteTime(summary.at)} className="text-caption text-text-muted">
            {formatDateUtc(summary.at)}
          </time>
        </p>
        <p className="whitespace-pre-wrap break-words text-body-md text-text-secondary">{summary.body}</p>
      </div>
    </li>
  );
}

/**
 * Task memory (P10, Figma 2:257 "Task memory"): the summaries newest first (agent run summaries violet with the outcome Badge,
 * human notes with their avatar), the hand-over history from the task's reassignments (who -> whom, note, instruction, branch),
 * and "Add note" (AddTaskSummary). DECISION: the history keeps the 3.3 heading "Reassignment history" as a sub-section, so the
 * existing region name stays stable for tests and screen-reader users.
 */
export function TaskMemorySection({ task }: { task: TaskWithEtag }) {
  const summaries = useTaskSummaries(task.id);
  const nameOf = useActorName(task.projectId);
  const [adding, setAdding] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);
  const items = summaries.data ?? [];
  const handovers = [...task.reassignments].sort((a, b) => b.at.localeCompare(a.at));

  const count = summaries.data ? summaries.data.length + handovers.length : undefined;

  return (
    <>
    <CollapsibleSection
      sectionId="memory"
      title="Task memory"
      hint={count === undefined ? undefined : `(${count})`}
      defaultOpen={sectionDefaults("memory", { count })}
      aside={
        <Button ref={opener} variant="secondary" onClick={() => setAdding(true)}>
          Add note
        </Button>
      }
    >
      {summaries.isPending ? (
        <p className="text-body-md text-text-muted">Loading the task memory…</p>
      ) : summaries.error ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load the task memory.</span>
          <Button variant="secondary" onClick={() => void summaries.refetch()}>
            Retry
          </Button>
        </div>
      ) : items.length === 0 ? (
        <p className="text-body-md text-text-muted">No summaries yet. Each agent run adds one; anyone can add a note.</p>
      ) : (
        <ol aria-label="Summaries, newest first" className="flex flex-col gap-2">
          {items.map((s) => (
            <SummaryItem key={s.id} summary={s} name={nameOf(s.author)} />
          ))}
        </ol>
      )}

      {handovers.length > 0 ? (
        <section aria-labelledby="reassignments-heading" className="flex flex-col gap-2">
          <h3 id="reassignments-heading" className="text-caption-medium text-text-secondary">
            Reassignment history
          </h3>
          <ol className="flex flex-col gap-2">
            {handovers.map((r) => (
              <li key={r.id} className="rounded-lg border border-border-default bg-bg-surface p-3 text-body-md">
                <p className="text-text-primary">
                  <span className={r.from.kind === "Agent" ? "text-text-agent" : undefined}>{nameOf(r.from)}</span> →{" "}
                  <span className={r.to.kind === "Agent" ? "text-text-agent" : undefined}>{nameOf(r.to)}</span>{" "}
                  <span className="text-caption text-text-muted">
                    on <time dateTime={r.at}>{formatAbsoluteTime(r.at)}</time> · branch{" "}
                    <span className="font-mono text-mono-sm">{r.branch}</span>
                  </span>
                </p>
                {r.contextNote ? <p className="mt-1 whitespace-pre-wrap text-text-secondary">{r.contextNote}</p> : null}
                {r.instruction ? (
                  <p className="mt-1 whitespace-pre-wrap text-text-secondary">
                    <span className="text-body-md-medium text-text-primary">Instruction: </span>
                    {r.instruction}
                  </p>
                ) : null}
              </li>
            ))}
          </ol>
        </section>
      ) : null}

    </CollapsibleSection>
      <AddNoteDialog task={task} open={adding} onClose={() => setAdding(false)} returnFocusRef={opener} />
    </>
  );
}
