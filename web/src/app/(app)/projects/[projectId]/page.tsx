"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useParams } from "next/navigation";
import { useMemo, useRef, useState, type KeyboardEvent } from "react";
import { Button, ColumnHeader, Input, Tab, TaskCard } from "@/components/ui";
import { LaterNote, PageHeader } from "@/components/shell/PageHeader";
import { ApiError, getBoard } from "@/lib/api/client";
import type { TaskCard as TaskCardDto, TaskStatus } from "@/lib/api/types";
import { initialsOf } from "@/lib/auth/AuthProvider";

const FILTERS = ["All", "Humans", "AI Agent", "Blocked"] as const;
type Filter = (typeof FILTERS)[number];

const COLUMN_TITLES: Record<TaskStatus, string> = {
  Backlog: "Backlog",
  ToDo: "ToDo",
  Doing: "Doing",
  Review: "Review",
  Done: "Done",
};

// DECISION (client-side filtering, ADR 0058): column counts reflect the active filter and search, so the
// number always matches the cards shown; the Figma only shows the unfiltered state.
function matches(task: TaskCardDto, filter: Filter, query: string) {
  if (filter === "Humans" && task.assignee?.kind !== "Human") return false;
  if (filter === "AI Agent" && task.assignee?.kind !== "Agent") return false;
  if (filter === "Blocked" && !task.blocked) return false;
  const q = query.trim().toLowerCase();
  return !q || task.title.toLowerCase().includes(q) || task.key.toLowerCase().includes(q);
}

function Card({ task, projectId }: { task: TaskCardDto; projectId: string }) {
  const kind = task.assignee ? (task.assignee.kind === "Agent" ? "agent" : "human") : "unassigned";
  const name =
    task.assigneeDisplayName ?? (kind === "agent" ? "AI Agent" : kind === "human" ? "Assigned" : "Unassigned");
  // DECISION: the domain has no free-form status tag, so derive it: Blocked when blocked, Done in the Done column.
  const done = task.status === "Done";
  return (
    <TaskCard
      href={`/projects/${encodeURIComponent(projectId)}/tasks/${encodeURIComponent(task.id)}`}
      taskKey={task.key}
      title={task.title}
      score={task.score}
      assigneeKind={kind}
      assigneeName={name}
      assigneeInitials={kind === "human" ? initialsOf(name) : undefined}
      variant={task.blocked ? "blocked" : kind === "agent" ? "agent" : "default"}
      status={task.blocked ? "Blocked" : done ? "Done" : undefined}
      statusTone={task.blocked ? "danger" : done ? "success" : undefined}
    />
  );
}

export default function BoardPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { data, isPending, error, refetch } = useQuery({
    queryKey: ["board", projectId],
    queryFn: () => getBoard(projectId),
  });
  const [filter, setFilter] = useState<Filter>("All");
  const [query, setQuery] = useState("");
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);

  const columns = useMemo(
    () => data?.columns.map((c) => ({ ...c, tasks: c.tasks.filter((t) => matches(t, filter, query)) })),
    [data, filter, query],
  );

  function onTabKey(event: KeyboardEvent, index: number) {
    const last = FILTERS.length - 1;
    const next =
      event.key === "ArrowRight" ? (index === last ? 0 : index + 1)
      : event.key === "ArrowLeft" ? (index === 0 ? last : index - 1)
      : event.key === "Home" ? 0
      : event.key === "End" ? last
      : null;
    if (next === null) return;
    event.preventDefault();
    setFilter(FILTERS[next]);
    tabRefs.current[next]?.focus();
  }

  if (error instanceof ApiError && error.status === 404) {
    return (
      <>
        <PageHeader crumb="TaskPilot / Projects" title="Project not found" />
        <p className="mt-4 text-body-md text-text-muted">
          This project does not exist or you do not have access to it.{" "}
          <Link href="/projects" className="focus-ring text-text-brand underline">
            Back to projects
          </Link>
        </p>
      </>
    );
  }

  const crumb = data?.projectName ? `${data.projectName}${data.projectKey ? ` (${data.projectKey})` : ""}` : "Project";

  return (
    <div className="flex h-full flex-col gap-4">
      <PageHeader
        crumb={`TaskPilot / ${crumb}`}
        title="Board"
        actions={
          <>
            <Button variant="secondary" disabled aria-describedby="board-later">
              Settings
            </Button>
            <Button disabled aria-describedby="board-later">
              + New task
            </Button>
            <LaterNote id="board-later" />
          </>
        }
      />
      <div className="flex items-center gap-6">
        <Input
          label="Search tasks"
          type="search"
          placeholder="Search tasks…"
          value={query}
          onChange={(e) => setQuery(e.target.value)}
        />
        <div role="tablist" aria-label="Filter by assignee" className="flex items-end gap-4 self-end">
          {FILTERS.map((f, i) => (
            <Tab
              key={f}
              ref={(el) => {
                tabRefs.current[i] = el;
              }}
              selected={filter === f}
              tabIndex={filter === f ? 0 : -1}
              onClick={() => setFilter(f)}
              onKeyDown={(e) => onTabKey(e, i)}
            >
              {f}
            </Tab>
          ))}
        </div>
      </div>
      {isPending ? (
        <p role="status" className="text-body-md text-text-muted">
          Loading board…
        </p>
      ) : error ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load the board.</span>
          <Button variant="secondary" onClick={() => void refetch()}>
            Retry
          </Button>
        </div>
      ) : (
        <div role="tabpanel" aria-label={`${filter} tasks`} className="grid min-h-0 flex-1 grid-cols-5 gap-4">
          {columns?.map((c) => (
            <section
              key={c.status}
              aria-label={COLUMN_TITLES[c.status]}
              className="flex min-w-0 flex-col gap-3 overflow-y-auto rounded-xl bg-bg-subtle p-3"
            >
              <ColumnHeader title={COLUMN_TITLES[c.status]} count={c.tasks.length} />
              {c.tasks.length === 0 ? (
                <p className="text-caption text-text-muted">No tasks</p>
              ) : (
                <ul className="flex flex-col gap-3">
                  {c.tasks.map((t) => (
                    <li key={t.id}>
                      <Card task={t} projectId={projectId} />
                    </li>
                  ))}
                </ul>
              )}
            </section>
          ))}
        </div>
      )}
    </div>
  );
}
