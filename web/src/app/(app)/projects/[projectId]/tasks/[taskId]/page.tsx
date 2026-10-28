"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import type { ReactNode } from "react";
import { Avatar, Badge, Button, Comment, Input, type BadgeTone } from "@/components/ui";
import { LaterNote, PageHeader } from "@/components/shell/PageHeader";
import { ApiError } from "@/lib/api/client";
import { useTask, useTaskActivity, useTaskComments } from "@/lib/api/tasks";
import type { Actor, ActivityEntry, Task, TaskStatus } from "@/lib/api/types";
import { initialsOf } from "@/lib/auth/AuthProvider";

const STATUS_TONE: Record<TaskStatus, BadgeTone> = {
  Backlog: "neutral",
  ToDo: "neutral",
  Doing: "brand",
  Review: "warning",
  Done: "success",
};

const ACTIVITY_LABEL: Record<ActivityEntry["type"], string> = {
  TaskCreated: "created the task",
  StatusChanged: "changed the status",
  Assigned: "assigned the task",
  Reassigned: "reassigned the task",
  Blocked: "flagged the task as blocked",
  Unblocked: "removed the block",
  CommentAdded: "added a comment",
  RefinementEvaluated: "evaluated the refinement",
  AgentRunStarted: "started an agent run",
  AgentRunFinished: "finished an agent run",
};

const LINK_LABEL = { RelatesTo: "Relates to", Blocks: "Blocks", DependsOn: "Depends on" } as const;

// DECISION: dates are shown in UTC so the page reads the same for everyone and in tests.
const DATE = new Intl.DateTimeFormat("en-GB", { day: "numeric", month: "short", year: "numeric", timeZone: "UTC" });
const DATE_TIME = new Intl.DateTimeFormat("en-GB", {
  day: "numeric",
  month: "short",
  year: "numeric",
  hour: "2-digit",
  minute: "2-digit",
  timeZone: "UTC",
});
const formatDate = (iso: string | null) => (iso ? DATE.format(new Date(iso)) : "—");

// DECISION: the API names only the task's reporter and assignee, so history entries show "AI Agent" or a generic "Teammate".
const actorLabel = (actor: Actor) => (actor.kind === "Agent" ? "AI Agent" : "Teammate");

const kindOf = (kind: Actor["kind"]) => (kind === "Agent" ? "agent" : "human");

function Section({ id, title, children }: { id: string; title: string; children: ReactNode }) {
  return (
    <section aria-labelledby={id} className="flex flex-col gap-3">
      <h2 id={id} className="text-heading-sm text-text-primary">
        {title}
      </h2>
      {children}
    </section>
  );
}

function Field({ label, children }: { label: string; children: ReactNode }) {
  return (
    <div className="flex flex-col gap-1">
      <dt className="text-overline uppercase text-text-muted">{label}</dt>
      <dd className="text-body-md text-text-primary">{children}</dd>
    </div>
  );
}

function Person({ name, kind }: { name: string; kind: "human" | "agent" }) {
  return (
    <span className="flex items-center gap-2">
      <Avatar kind={kind} initials={kind === "human" ? initialsOf(name) : undefined} label={name} />
      <span className={kind === "agent" ? "text-text-agent" : undefined}>{name}</span>
    </span>
  );
}

function ErrorRetry({ message, onRetry }: { message: string; onRetry: () => void }) {
  return (
    <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
      <span>{message}</span>
      <Button variant="secondary" onClick={onRetry}>
        Retry
      </Button>
    </div>
  );
}

function MetaPanel({ task }: { task: Task }) {
  const assignee = task.assignee;
  return (
    <aside aria-label="Task details" className="flex w-90 shrink-0 flex-col gap-4 rounded-lg bg-bg-subtle p-5">
      <dl className="flex flex-col gap-4">
        <Field label="Assignee">
          <div className="flex items-center justify-between gap-2">
            {assignee ? (
              <Person name={task.assigneeDisplayName ?? actorLabel(assignee)} kind={kindOf(assignee.kind)} />
            ) : (
              <span className="flex items-center gap-2 text-text-muted">
                <Avatar kind="unassigned" />
                Unassigned
              </span>
            )}
            <Button variant="secondary" disabled aria-describedby="task-later">
              Reassign
            </Button>
          </div>
        </Field>
        <Field label="Reporter">
          <Person name={task.reporterDisplayName} kind={kindOf(task.reporter.kind)} />
        </Field>
        <Field label="Score">{task.score === null ? "—" : task.score}</Field>
        <Field label="Working branch">
          {task.workingBranch ? <span className="font-mono text-mono-sm">{task.workingBranch}</span> : "—"}
        </Field>
        <div className="grid grid-cols-3 gap-3">
          <Field label="Reported">{formatDate(task.reportedAt)}</Field>
          <Field label="Updated">{formatDate(task.updatedAt)}</Field>
          <Field label="Resolved">{formatDate(task.resolvedAt)}</Field>
        </div>
      </dl>
      <div className="flex flex-col gap-2">
        <h2 className="text-overline uppercase text-text-muted">Linked tasks</h2>
        {task.links.length === 0 ? (
          <p className="text-body-md text-text-muted">No linked tasks</p>
        ) : (
          <ul className="flex flex-col gap-1 text-body-md text-text-primary">
            {task.links.map((l) => (
              <li key={l.id}>
                <span className="text-text-muted">{LINK_LABEL[l.linkType]}</span>{" "}
                <Link
                  href={`/projects/${encodeURIComponent(task.projectId)}/tasks/${encodeURIComponent(l.targetTaskId)}`}
                  className="focus-ring font-mono text-mono-sm text-text-brand underline"
                >
                  {l.targetTaskId.slice(0, 8)}
                </Link>
              </li>
            ))}
          </ul>
        )}
        <Button variant="ghost" disabled aria-describedby="task-later" className="self-start">
          + Link task
        </Button>
      </div>
      <div className="flex flex-col gap-2">
        <h2 className="text-overline uppercase text-text-muted">Attachments</h2>
        <Button variant="ghost" disabled aria-describedby="task-later" className="self-start">
          + Upload
        </Button>
      </div>
      <Button variant="secondary" disabled aria-describedby="task-later">
        Flag as blocked
      </Button>
      <LaterNote id="task-later" />
    </aside>
  );
}

function ReassignmentHistory({ task }: { task: Task }) {
  if (task.reassignments.length === 0) return null;
  return (
    <Section id="reassignments-heading" title="Reassignment history">
      <ol className="flex flex-col gap-2">
        {task.reassignments.map((r) => (
          <li key={r.id} className="rounded-lg border border-border-default bg-bg-surface p-3 text-body-md">
            <p className="text-text-primary">
              {actorLabel(r.from)} → {actorLabel(r.to)}{" "}
              <span className="text-caption text-text-muted">
                on {DATE_TIME.format(new Date(r.at))} · branch{" "}
                <span className="font-mono text-mono-sm">{r.branch}</span>
              </span>
            </p>
            {r.contextNote ? <p className="mt-1 text-text-secondary">{r.contextNote}</p> : null}
            {r.instruction ? <p className="mt-1 text-text-secondary">Instruction: {r.instruction}</p> : null}
          </li>
        ))}
      </ol>
    </Section>
  );
}

function Comments({ taskId }: { taskId: string }) {
  const { data, isPending, error, refetch } = useTaskComments(taskId);
  return (
    <Section id="comments-heading" title={data ? `Comments (${data.length})` : "Comments"}>
      {isPending ? (
        <p role="status" className="text-body-md text-text-muted">
          Loading comments…
        </p>
      ) : error ? (
        <ErrorRetry message="Could not load comments." onRetry={() => void refetch()} />
      ) : data.length === 0 ? (
        <p className="text-body-md text-text-muted">No comments yet</p>
      ) : (
        <ul className="flex flex-col gap-4">
          {data.map((c) => (
            <li key={c.id}>
              <Comment
                author={c.authorDisplayName}
                authorKind={kindOf(c.author.kind)}
                initials={c.author.kind === "Human" ? initialsOf(c.authorDisplayName) : undefined}
                meta={`${DATE_TIME.format(new Date(c.createdAt))}${c.editedAt ? " · edited" : ""}`}
              >
                <p className="whitespace-pre-wrap">{c.body}</p>
              </Comment>
            </li>
          ))}
        </ul>
      )}
      <div className="flex items-end gap-2">
        <Input
          label="Write a comment"
          placeholder="Write a comment or answer the analyst…"
          disabled
          aria-describedby="task-later"
          className="w-full"
        />
        <Button disabled aria-describedby="task-later">
          Comment
        </Button>
      </div>
    </Section>
  );
}

function Activity({ taskId }: { taskId: string }) {
  const { data, isPending, error, refetch } = useTaskActivity(taskId);
  return (
    <Section id="activity-heading" title="Activity">
      {isPending ? (
        <p role="status" className="text-body-md text-text-muted">
          Loading activity…
        </p>
      ) : error ? (
        <ErrorRetry message="Could not load activity." onRetry={() => void refetch()} />
      ) : data.length === 0 ? (
        <p className="text-body-md text-text-muted">No activity yet</p>
      ) : (
        <ol className="flex flex-col gap-3 border-l border-border-default pl-4">
          {data.map((a) => (
            <li key={a.id} className="flex flex-col gap-0.5 text-body-md">
              <p className="text-text-primary">
                <span className={a.actor.kind === "Agent" ? "text-text-agent" : "text-text-primary"}>
                  {a.actorDisplayName}
                </span>{" "}
                {ACTIVITY_LABEL[a.type]}
              </p>
              {a.data ? <p className="text-text-secondary">{a.data}</p> : null}
              <p className="text-caption text-text-muted">{DATE_TIME.format(new Date(a.occurredAt))}</p>
            </li>
          ))}
        </ol>
      )}
    </Section>
  );
}

export default function TaskDetailPage() {
  const { projectId, taskId } = useParams<{ projectId: string; taskId: string }>();
  const { data: task, isPending, error, refetch } = useTask(taskId);
  const back = (
    <Link href={`/projects/${encodeURIComponent(projectId)}`} className="focus-ring text-body-md text-text-brand underline">
      ← Back to board
    </Link>
  );

  if (error instanceof ApiError && error.status === 404) {
    return (
      <>
        <PageHeader crumb="TaskPilot / Projects" title="Task not found" />
        <p className="mt-4 text-body-md text-text-muted">
          This task does not exist or you do not have access to it. {back}
        </p>
      </>
    );
  }

  if (isPending || error) {
    return (
      <div className="flex flex-col gap-4">
        {back}
        {error ? (
          <ErrorRetry message="Could not load the task." onRetry={() => void refetch()} />
        ) : (
          <p role="status" className="text-body-md text-text-muted">
            Loading task…
          </p>
        )}
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-5">
      <nav aria-label="Breadcrumb" className="flex items-center gap-3">
        {back}
        <span className="text-caption text-text-muted">
          TaskPilot / {task.projectName} ({task.projectKey}) / {task.key}
        </span>
      </nav>
      <header className="flex flex-wrap items-center gap-3">
        <h1 className="text-heading-xl text-text-primary">{task.title}</h1>
        <Badge tone={STATUS_TONE[task.status]}>{task.status}</Badge>
        <span className="font-mono text-mono-sm text-text-muted">{task.key}</span>
      </header>
      {task.blocked ? (
        <div
          role="alert"
          className="rounded-lg border border-bg-danger bg-bg-danger-subtle p-3 text-body-md text-text-danger"
        >
          <p className="text-body-md-medium">Blocked</p>
          <p>{task.blocked.text}</p>
        </div>
      ) : null}
      <div className="flex items-start gap-6">
        <div className="flex min-w-0 flex-1 flex-col gap-6">
          <Section id="description-heading" title="Description">
            <div className="flex items-start justify-between gap-4">
              {task.description ? (
                <p className="whitespace-pre-wrap text-body-md text-text-primary">{task.description}</p>
              ) : (
                <p className="text-body-md text-text-muted">No description</p>
              )}
              <Button variant="ghost" disabled aria-describedby="task-later">
                Edit
              </Button>
            </div>
          </Section>
          <ReassignmentHistory task={task} />
          <Comments taskId={task.id} />
          <Activity taskId={task.id} />
        </div>
        <MetaPanel task={task} />
      </div>
    </div>
  );
}
