"use client";

import { useQuery } from "@tanstack/react-query";
import Link from "next/link";
import { QueryGate } from "@/components/common/QueryGate";
import { Avatar, Badge } from "@/components/ui";
import { formatDateUtc } from "@/lib/activity";
import { adminKeys, listProjectAccess, useTeams } from "@/lib/api/admin";
import { useAllProjectMembers } from "@/lib/api/repository";
import { initialsOf } from "@/lib/auth/AuthProvider";

export const ADMIN_PROJECTS_HREF = "/admin?tab=projects";
// DECISION: ListProjectAccess returns team ids only and ListTeams shows a non-administrator just their own teams, so another
// team's name cannot be resolved; it is shown by this label. Rejected: hiding the row (the list would be wrong).
export const HIDDEN_TEAM = "A team you are not a member of";

function TeamsWithAccess({ projectId }: { projectId: string }) {
  // The Admin tab's key, so a grant or revoke made there refreshes this list.
  const access = useQuery({ queryKey: adminKeys.projectAccess(projectId), queryFn: () => listProjectAccess(projectId) });
  const teams = useTeams();
  return (
    <div className="flex flex-col gap-2">
      <h3 id="teams-with-access-heading" className="text-heading-sm text-text-primary">
        Teams with access
      </h3>
      <QueryGate query={access} what="teams with access">
        {({ items }) =>
          items.length === 0 ? (
            <p className="text-body-md text-text-muted">No team has access yet.</p>
          ) : (
            <ul aria-labelledby="teams-with-access-heading" className="flex flex-col divide-y divide-border-default">
              {items.map((grant) => (
                <li key={grant.teamId} className="flex items-center justify-between gap-3 py-2">
                  <span className="min-w-0 truncate text-body-md text-text-primary">
                    {teams.isPending ? "Loading…" : (teams.data?.items.find((t) => t.id === grant.teamId)?.name ?? HIDDEN_TEAM)}
                  </span>
                  <span className="shrink-0 text-caption text-text-muted">Granted {formatDateUtc(grant.grantedAt)}</span>
                </li>
              ))}
            </ul>
          )
        }
      </QueryGate>
    </div>
  );
}

function Members({ projectId }: { projectId: string }) {
  const members = useAllProjectMembers(projectId);
  return (
    <div className="flex flex-col gap-2">
      <h3 id="project-members-heading" className="text-heading-sm text-text-primary">
        Members
      </h3>
      <QueryGate query={members} what="members">
        {(items) =>
          items.length === 0 ? (
            <p className="text-body-md text-text-muted">No members yet.</p>
          ) : (
            <ul aria-labelledby="project-members-heading" className="flex flex-col divide-y divide-border-default">
              {items.map((member) => (
                <li key={member.id} className="flex items-center gap-3 py-2">
                  {/* Hidden from assistive tech: the name follows as text. */}
                  <Avatar size="md" initials={initialsOf(member.displayName)} aria-hidden="true" />
                  <span className="min-w-0 flex-1 truncate text-body-md text-text-primary">{member.displayName}</span>
                  {member.isActive ? null : <Badge>Inactive</Badge>}
                </li>
              ))}
            </ul>
          )
        }
      </QueryGate>
    </div>
  );
}

/** "Members and access", read-only (G11): grants and team membership are managed in Admin. */
export function MembersSection({ projectId, isAdmin }: { projectId: string; isAdmin: boolean }) {
  return (
    <section
      aria-labelledby="members-heading"
      className="flex flex-col gap-4 rounded-lg border border-border-default bg-bg-surface p-5"
    >
      <div className="flex items-center justify-between gap-3">
        <h2 id="members-heading" className="text-heading-md text-text-primary">
          Members and access
        </h2>
        {isAdmin ? (
          <Link href={ADMIN_PROJECTS_HREF} className="focus-ring text-body-md-medium text-text-brand underline">
            Manage in Admin
          </Link>
        ) : null}
      </div>
      <TeamsWithAccess projectId={projectId} />
      <Members projectId={projectId} />
    </section>
  );
}
