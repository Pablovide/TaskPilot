"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { Badge, Button } from "@/components/ui";
import { LaterNote, PageHeader } from "@/components/shell/PageHeader";
import { listProjects } from "@/lib/api/client";
import type { Project } from "@/lib/api/types";

function ProjectCard({ project }: { project: Project }) {
  const stats = [
    project.openTaskCount !== undefined ? `${project.openTaskCount} open` : null,
    project.memberCount !== undefined ? `${project.memberCount} ${project.memberCount === 1 ? "member" : "members"}` : null,
  ].filter(Boolean);
  return (
    <Link
      href={`/projects/${project.id}`}
      className="focus-ring flex flex-col gap-3 rounded-lg border border-border-default bg-bg-surface p-4 shadow-sm tp-hover:border-border-strong"
    >
      <div className="flex items-center justify-between gap-2">
        <h2 className="truncate text-heading-md text-text-primary">{project.name}</h2>
        {project.role ? <Badge>{project.role}</Badge> : null}
      </div>
      <p className="text-body-sm text-text-secondary">{project.description || "No description"}</p>
      <p className="font-mono text-mono-sm text-text-muted">
        {project.key} · {project.hasRepository ? "Repository linked" : "No repository linked"}
      </p>
      <p className="text-right text-caption text-text-muted">{stats.join(" · ")}</p>
    </Link>
  );
}

export default function ProjectsPage() {
  const { data, isPending, isError, refetch } = useQuery({ queryKey: ["projects"], queryFn: listProjects });

  return (
    <>
      <PageHeader
        crumb="TaskPilot / Projects"
        title="Projects"
        actions={
          <>
            <Button disabled aria-describedby="new-project-later">
              + New project
            </Button>
            <LaterNote id="new-project-later" />
          </>
        }
      />
      <div className="mt-4">
        {isPending ? (
          <p role="status" className="text-body-md text-text-muted">
            Loading projects…
          </p>
        ) : isError ? (
          <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
            <span>Could not load projects.</span>
            <Button variant="secondary" onClick={() => void refetch()}>
              Retry
            </Button>
          </div>
        ) : data.items.length === 0 ? (
          <p className="text-body-md text-text-muted">You have no projects yet.</p>
        ) : (
          <ul className="grid grid-cols-3 gap-4 max-xl:grid-cols-2">
            {data.items.map((p) => (
              <li key={p.id} className="flex flex-col">
                <ProjectCard project={p} />
              </li>
            ))}
          </ul>
        )}
      </div>
    </>
  );
}
