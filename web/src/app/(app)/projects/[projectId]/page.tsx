"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useCallback, useRef, useState, type KeyboardEvent } from "react";
import { Board } from "@/components/board/Board";
import { NewTaskDialog } from "@/components/board/NewTaskDialog";
import { Button, Input, Tab } from "@/components/ui";
import { PageHeader } from "@/components/shell/PageHeader";
import { ApiError, getBoard } from "@/lib/api/client";
import { boardKeys } from "@/lib/api/tasks";
import type { TaskCard as TaskCardDto } from "@/lib/api/types";

const FILTERS = ["All", "Humans", "AI Agent", "Blocked"] as const;
type Filter = (typeof FILTERS)[number];

// DECISION (client-side filtering, ADR 0058): column counts reflect the active filter and search, so the
// number always matches the cards shown; the Figma only shows the unfiltered state.
function matches(task: TaskCardDto, filter: Filter, query: string) {
  if (filter === "Humans" && task.assignee?.kind !== "Human") return false;
  if (filter === "AI Agent" && task.assignee?.kind !== "Agent") return false;
  if (filter === "Blocked" && !task.blocked) return false;
  const q = query.trim().toLowerCase();
  return !q || task.title.toLowerCase().includes(q) || task.key.toLowerCase().includes(q);
}

export default function BoardPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const router = useRouter();
  const { data, isPending, error, refetch } = useQuery({
    queryKey: boardKeys.detail(projectId),
    queryFn: () => getBoard(projectId),
  });
  const [filter, setFilter] = useState<Filter>("All");
  const [query, setQuery] = useState("");
  const tabRefs = useRef<(HTMLButtonElement | null)[]>([]);

  const [newTaskOpen, setNewTaskOpen] = useState(false);
  const [focusTaskId, setFocusTaskId] = useState<string | null>(null);
  const visible = useCallback((task: TaskCardDto) => matches(task, filter, query), [filter, query]);
  const clearFocus = useCallback(() => setFocusTaskId(null), []);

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
            {/* DECISION: stays a Button (design primitive, same role as before) that navigates client-side, not a styled link. */}
            <Button variant="secondary" onClick={() => router.push(`/projects/${projectId}/settings`)}>
              Settings
            </Button>
            <Button onClick={() => setNewTaskOpen(true)}>+ New task</Button>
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
        <div role="tablist" aria-label="Filter by assignee" className="flex shrink-0 items-end gap-4 self-end whitespace-nowrap">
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
        <p className="ml-auto min-w-0 max-w-sm text-right text-caption text-text-muted">
          Drag &amp; drop · keyboard: Space to pick up, arrows to move, Space to drop, Escape to cancel
        </p>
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
        <div role="tabpanel" aria-label={`${filter} tasks`} className="grid min-h-0 flex-1 grid-cols-5 grid-rows-1 gap-4">
          {data ? (
            <Board
              projectId={projectId}
              board={data}
              matches={visible}
              onAddTask={() => setNewTaskOpen(true)}
              focusTaskId={focusTaskId}
              onFocused={clearFocus}
            />
          ) : null}
        </div>
      )}
      <NewTaskDialog
        projectId={projectId}
        open={newTaskOpen}
        onClose={() => setNewTaskOpen(false)}
        onCreated={(task) => setFocusTaskId(task.id)}
      />
    </div>
  );
}
