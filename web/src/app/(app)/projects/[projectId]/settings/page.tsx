"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { MembersSection } from "@/components/settings/MembersSection";
import { RepositorySection } from "@/components/settings/RepositorySection";
import { PageHeader } from "@/components/shell/PageHeader";
import { Button } from "@/components/ui";
import { ApiError } from "@/lib/api/client";
import { useProject } from "@/lib/api/repository";
import { useAuth } from "@/lib/auth/AuthProvider";

/** Figma 06 "Project settings" (2:485). */
export default function ProjectSettingsPage() {
  const { projectId } = useParams<{ projectId: string }>();
  const { user } = useAuth();
  const { data: project, error, refetch } = useProject(projectId);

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

  const isAdmin = user?.role === "Admin";
  return (
    <div className="flex flex-col gap-5">
      <PageHeader crumb={`TaskPilot / ${project ? `${project.name} (${project.key})` : "Project"} / Settings`} title="Project settings" />
      {project ? (
        // DECISION: of Figma's tab strip (General, Members, Repository, Agents) and right column only Members and Repository
        // are built, so there are no tabs and both sections are stacked in the design's order (G11).
        // Keyed by project: switching in the sidebar must not carry form text (or a typed token) to another project.
        <div key={projectId} className="flex max-w-3xl flex-col gap-5">
          <MembersSection projectId={projectId} isAdmin={isAdmin} />
          <RepositorySection projectId={projectId} archived={project.archived} />
          {/* DECISION: the AI section of 06 is not built (the provider is installation-wide, 3.5a); administrators get a pointer. */}
          {isAdmin ? (
            <p className="text-body-md text-text-muted">
              The AI provider is installation-wide. Configure it in{" "}
              <Link href="/admin" className="focus-ring text-text-brand underline">
                Admin
              </Link>
              .
            </p>
          ) : null}
        </div>
      ) : error ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load the project.</span>
          <Button variant="secondary" onClick={() => void refetch()}>
            Retry
          </Button>
        </div>
      ) : (
        <p role="status" className="text-body-md text-text-muted">
          Loading project settings…
        </p>
      )}
    </div>
  );
}
