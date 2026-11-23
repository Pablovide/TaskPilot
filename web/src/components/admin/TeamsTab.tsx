"use client";

import { useState, type FormEvent } from "react";
import { Badge, Button } from "@/components/ui";
import { useAdminMutations, useTeams, useUsers } from "@/lib/api/admin";
import { toProblemView } from "@/lib/api/problem";
import type { Team, User } from "@/lib/api/types";
import { CreateTeamDialog } from "./CreateTeamDialog";
import { FormMessage } from "@/components/common/FormMessage";
import { QueryGate } from "@/components/common/QueryGate";
import { Select } from "@/components/common/Select";
import { Table, Td, Th, THead, Tr } from "./Table";

function TeamDetail({ team, users }: { team: Team; users: User[] }) {
  const { addTeamMember, removeTeamMember } = useAdminMutations();
  const [userId, setUserId] = useState("");
  const byId = new Map(users.map((u) => [u.id, u]));
  const inTeam = new Set(team.members.map((m) => m.userId));
  const candidates = users.filter((u) => u.isActive && !inTeam.has(u.id));
  const addProblem = addTeamMember.isError ? toProblemView(addTeamMember.error, ["userId"]) : undefined;
  const removeProblem = removeTeamMember.isError ? toProblemView(removeTeamMember.error, []).form : undefined;

  function onAdd(event: FormEvent) {
    event.preventDefault();
    if (!userId) return;
    addTeamMember.mutate({ teamId: team.id, userId }, { onSuccess: () => setUserId("") });
  }

  return (
    <section aria-labelledby="team-detail-title" className="flex flex-col gap-4 rounded-lg border border-border-default bg-bg-surface p-4">
      <h2 id="team-detail-title" className="text-heading-md text-text-primary">
        {team.name}
      </h2>
      {team.members.length === 0 ? (
        <p className="text-body-md text-text-muted">This team has no members yet.</p>
      ) : (
        <ul className="flex flex-col divide-y divide-border-default">
          {team.members.map((m) => {
            const u = byId.get(m.userId);
            const name = u?.displayName ?? "Unknown user";
            return (
              <li key={m.userId} className="flex items-center justify-between gap-3 py-2">
                <span className="flex items-center gap-2 text-body-md text-text-primary">
                  {name}
                  {u ? <span className="text-caption text-text-muted">{u.email}</span> : null}
                  {u && !u.isActive ? <Badge>Inactive</Badge> : null}
                </span>
                <Button
                  variant="secondary"
                  aria-label={`Remove ${name} from ${team.name}`}
                  disabled={removeTeamMember.isPending}
                  onClick={() => removeTeamMember.mutate({ teamId: team.id, userId: m.userId })}
                >
                  Remove
                </Button>
              </li>
            );
          })}
        </ul>
      )}
      <FormMessage message={removeProblem} />
      <form onSubmit={onAdd} className="flex items-end gap-2">
        <Select
          label="Add member"
          name="userId"
          className="max-w-xs"
          value={userId}
          onChange={(e) => setUserId(e.target.value)}
          error={addProblem?.fields.userId}
          hint={candidates.length === 0 ? "Every active user is already in this team." : undefined}
        >
          <option value="">Select an active user…</option>
          {candidates.map((u) => (
            <option key={u.id} value={u.id}>
              {u.displayName} ({u.email})
            </option>
          ))}
        </Select>
        <Button type="submit" disabled={!userId || addTeamMember.isPending}>
          Add
        </Button>
      </form>
      <FormMessage message={addProblem?.form} />
    </section>
  );
}

export function TeamsTab() {
  const teams = useTeams();
  const users = useUsers();
  const [creating, setCreating] = useState(false);
  const [selectedId, setSelectedId] = useState<string | null>(null);

  return (
    <section className="flex flex-col gap-4" aria-label="Teams">
      <div className="flex justify-end">
        <Button onClick={() => setCreating(true)}>New team</Button>
      </div>
      <QueryGate query={teams} what="teams">
        {(list) => {
          const selected = list.items.find((t) => t.id === selectedId);
          return (
            <>
              <Table caption="Teams">
                <THead>
                  <Th>Team</Th>
                  <Th>Members</Th>
                  <Th className="text-right">Actions</Th>
                </THead>
                <tbody>
                  {list.items.length === 0 ? (
                    <Tr>
                      <Td colSpan={3} className="text-text-muted">
                        No teams yet.
                      </Td>
                    </Tr>
                  ) : (
                    list.items.map((t) => (
                      <Tr key={t.id}>
                        <Td className="text-body-md-medium">{t.name}</Td>
                        <Td className="text-text-secondary">{t.members.length}</Td>
                        <Td>
                          <div className="flex justify-end">
                            <Button variant="secondary" aria-label={`Manage ${t.name}`} aria-pressed={t.id === selectedId} onClick={() => setSelectedId(t.id === selectedId ? null : t.id)}>
                              {t.id === selectedId ? "Hide" : "Manage"}
                            </Button>
                          </div>
                        </Td>
                      </Tr>
                    ))
                  )}
                </tbody>
              </Table>
              {selected ? (
                <QueryGate query={users} what="users">
                  {(userList) => <TeamDetail key={selected.id} team={selected} users={userList} />}
                </QueryGate>
              ) : null}
            </>
          );
        }}
      </QueryGate>
      <CreateTeamDialog open={creating} onClose={() => setCreating(false)} />
    </section>
  );
}
