"use client";

import { useQuery } from "@tanstack/react-query";
import { useState, type FormEvent } from "react";
import { Badge, Button } from "@/components/ui";
import { useAdminMutations, useProjectAccessMap, useTeams } from "@/lib/api/admin";
import { listAllProjects } from "@/lib/api/client";
import { toProblemView } from "@/lib/api/problem";
import type { Project, ProjectAccess, Team } from "@/lib/api/types";
import { CreateProjectDialog } from "./CreateProjectDialog";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { QueryGate } from "@/components/common/QueryGate";
import { Select } from "@/components/common/Select";
import { Table, Td, Th, THead, Tr } from "./Table";

function AccessDialog({ project, grants, teams, onClose }: { project: Project; grants: ProjectAccess[]; teams: Team[]; onClose: () => void }) {
  const { grantProjectAccess, revokeProjectAccess } = useAdminMutations();
  const [teamId, setTeamId] = useState("");
  const granted = new Set(grants.map((g) => g.teamId));
  const byId = new Map(teams.map((t) => [t.id, t]));
  const candidates = teams.filter((t) => !granted.has(t.id));
  const grantProblem = grantProjectAccess.isError ? toProblemView(grantProjectAccess.error, ["teamId"]) : undefined;
  const revokeProblem = revokeProjectAccess.isError ? toProblemView(revokeProjectAccess.error, []).form : undefined;

  function onGrant(event: FormEvent) {
    event.preventDefault();
    if (!teamId) return;
    grantProjectAccess.mutate({ projectId: project.id, teamId }, { onSuccess: () => setTeamId("") });
  }

  return (
    <Dialog open onClose={onClose} title={`Access to ${project.name}`} description="Members of a granted team can see and work on the project. Administrators always can.">
      {grants.length === 0 ? (
        <p className="text-body-md text-text-muted">No team has access yet.</p>
      ) : (
        <ul className="flex flex-col divide-y divide-border-default">
          {grants.map((g) => {
            const name = byId.get(g.teamId)?.name ?? "Unknown team";
            return (
              <li key={g.teamId} className="flex items-center justify-between gap-3 py-2">
                <span className="text-body-md text-text-primary">{name}</span>
                <Button
                  variant="secondary"
                  aria-label={`Revoke ${name} from ${project.name}`}
                  disabled={revokeProjectAccess.isPending}
                  onClick={() => revokeProjectAccess.mutate({ projectId: project.id, teamId: g.teamId })}
                >
                  Revoke
                </Button>
              </li>
            );
          })}
        </ul>
      )}
      <FormMessage message={revokeProblem} />
      <form onSubmit={onGrant} className="flex items-end gap-2">
        <Select
          label="Grant access to a team"
          name="teamId"
          value={teamId}
          onChange={(e) => setTeamId(e.target.value)}
          error={grantProblem?.fields.teamId}
          hint={candidates.length === 0 ? "Every team already has access." : undefined}
        >
          <option value="">Select a team…</option>
          {candidates.map((t) => (
            <option key={t.id} value={t.id}>
              {t.name}
            </option>
          ))}
        </Select>
        <Button type="submit" disabled={!teamId || grantProjectAccess.isPending}>
          Grant
        </Button>
      </form>
      <FormMessage message={grantProblem?.form} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Close
        </Button>
      </DialogActions>
    </Dialog>
  );
}

function ProjectRow({ project, grants, teams, onManage }: { project: Project; grants: ProjectAccess[] | undefined; teams: Team[]; onManage: () => void }) {
  const { archiveProject, unarchiveProject } = useAdminMutations();
  const toggle = project.archived ? unarchiveProject : archiveProject;
  const names = grants?.map((g) => teams.find((t) => t.id === g.teamId)?.name ?? "Unknown team");
  const error = toggle.isError ? toProblemView(toggle.error, []).form : undefined;
  return (
    <Tr>
      <Td className="font-mono text-mono-sm">{project.key}</Td>
      <Td className="text-body-md-medium">{project.name}</Td>
      <Td>{project.archived ? <Badge tone="warning">Archived</Badge> : <Badge tone="success">Active</Badge>}</Td>
      <Td className="text-text-secondary">{names === undefined ? "Loading…" : names.length > 0 ? names.join(", ") : "None"}</Td>
      <Td>
        <div className="flex flex-wrap justify-end gap-2">
          <Button variant="secondary" aria-label={`Manage access to ${project.name}`} onClick={onManage}>
            Access
          </Button>
          <Button
            variant="secondary"
            aria-label={`${project.archived ? "Unarchive" : "Archive"} ${project.name}`}
            disabled={toggle.isPending}
            onClick={() => toggle.mutate(project.id)}
          >
            {project.archived ? "Unarchive" : "Archive"}
          </Button>
        </div>
        {error ? (
          <p role="alert" className="pt-1 text-right text-caption text-text-danger">
            {error}
          </p>
        ) : null}
      </Td>
    </Tr>
  );
}

export function ProjectsTab() {
  // Own key under the "projects" prefix: every invalidation of ["projects"] still refreshes it (review 1 #1).
  const projects = useQuery({ queryKey: ["projects", { includeArchived: true }], queryFn: listAllProjects });
  const teams = useTeams();
  const access = useProjectAccessMap(projects.data?.items ?? []);
  const [creating, setCreating] = useState(false);
  const [accessFor, setAccessFor] = useState<string | null>(null);
  const teamList = teams.data?.items ?? [];
  const accessProject = projects.data?.items.find((p) => p.id === accessFor);

  return (
    <section className="flex flex-col gap-4" aria-label="Projects">
      <div className="flex justify-end">
        <Button onClick={() => setCreating(true)}>New project</Button>
      </div>
      <QueryGate query={projects} what="projects">
        {(data) => (
          <Table caption="Projects">
            <THead>
              <Th>Key</Th>
              <Th>Name</Th>
              <Th>Status</Th>
              <Th>Teams with access</Th>
              <Th className="text-right">Actions</Th>
            </THead>
            <tbody>
              {data.items.length === 0 ? (
                <Tr>
                  <Td colSpan={5} className="text-text-muted">
                    No projects yet.
                  </Td>
                </Tr>
              ) : (
                data.items.map((p) => <ProjectRow key={p.id} project={p} grants={access.byProject.get(p.id)} teams={teamList} onManage={() => setAccessFor(p.id)} />)
              )}
            </tbody>
          </Table>
        )}
      </QueryGate>
      <CreateProjectDialog open={creating} onClose={() => setCreating(false)} />
      {accessProject ? <AccessDialog key={accessProject.id} project={accessProject} grants={access.byProject.get(accessProject.id) ?? []} teams={teamList} onClose={() => setAccessFor(null)} /> : null}
    </section>
  );
}
