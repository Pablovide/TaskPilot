"use client";

import { useState, type FormEvent } from "react";
import { Badge, Button } from "@/components/ui";
import { useAdminMutations, useTeams, useUsers } from "@/lib/api/admin";
import { toProblemView } from "@/lib/api/problem";
import type { Role, Team, User } from "@/lib/api/types";
import { useAuth } from "@/lib/auth/AuthProvider";
import { ConfirmDialog } from "@/components/common/ConfirmDialog";
import { CreateUserDialog } from "./CreateUserDialog";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { QueryGate } from "@/components/common/QueryGate";
import { Select } from "@/components/common/Select";
import { Table, Td, Th, THead, Tr } from "./Table";

// B10: self-demotion / self-deactivation is allowed unless it trips LastAdmin (the server answers 409); the UI warns first.
const SELF_WARNING = "This is your own account. You will lose administrator access (your current session keeps it for up to 15 minutes).";
const SELF_DEACTIVATE_WARNING =
  "This is your own account. Your current session keeps working for up to 15 minutes; after that you cannot sign in again until another administrator reactivates it.";

function ChangeRoleDialog({ user, isSelf, onClose }: { user: User; isSelf: boolean; onClose: () => void }) {
  const { changeUserRole } = useAdminMutations();
  const [role, setRole] = useState<Role>(user.role);
  const [confirming, setConfirming] = useState(false);
  const demoting = user.role === "Admin" && role === "Member";
  const problem = changeUserRole.isError ? toProblemView(changeUserRole.error, ["role"]) : undefined;

  function submit() {
    changeUserRole.mutate({ userId: user.id, role }, { onSuccess: onClose });
  }

  function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (demoting && !confirming) setConfirming(true);
    else submit();
  }

  return (
    <Dialog
      open
      onClose={onClose}
      title={confirming ? "Demote administrator?" : "Change role"}
      description={confirming ? `${user.displayName} will become a Member and lose every administrator capability.` : `Global role of ${user.displayName}.`}
    >
      <form onSubmit={onSubmit} className="flex flex-col gap-4">
        {confirming ? (
          isSelf ? (
            <p className="rounded-md border border-border-default bg-bg-warning-subtle px-3 py-2 text-body-md text-text-warning">{SELF_WARNING}</p>
          ) : null
        ) : (
          <Select label="Role" name="role" value={role} onChange={(e) => setRole(e.target.value as Role)} error={problem?.fields.role}>
            <option value="Member">Member</option>
            <option value="Admin">Admin</option>
          </Select>
        )}
        <FormMessage message={problem?.form} />
        <DialogActions>
          <Button variant="secondary" onClick={confirming ? () => setConfirming(false) : onClose}>
            {confirming ? "Back" : "Cancel"}
          </Button>
          <Button type="submit" variant={confirming ? "danger" : "primary"} disabled={changeUserRole.isPending}>
            {changeUserRole.isPending ? "Saving…" : confirming ? "Demote" : "Save"}
          </Button>
        </DialogActions>
      </form>
    </Dialog>
  );
}

function UserRow({ user, teams, isSelf, onChangeRole, onDeactivate }: { user: User; teams: Team[]; isSelf: boolean; onChangeRole: () => void; onDeactivate: () => void }) {
  const { reactivateUser } = useAdminMutations();
  const memberOf = teams.filter((t) => t.members.some((m) => m.userId === user.id)).map((t) => t.name);
  const reactivateError = reactivateUser.isError ? toProblemView(reactivateUser.error, []).form : undefined;
  return (
    <Tr>
      <Td>
        <span className="text-body-md-medium">{user.displayName}</span>
        {isSelf ? <span className="ml-2 text-caption text-text-muted">(you)</span> : null}
      </Td>
      <Td className="text-text-secondary">{user.email}</Td>
      <Td>
        <Badge tone={user.role === "Admin" ? "brand" : "neutral"}>{user.role}</Badge>
      </Td>
      <Td>
        <Badge tone={user.isActive ? "success" : "neutral"}>{user.isActive ? "Active" : "Inactive"}</Badge>
      </Td>
      <Td className="text-text-secondary">{memberOf.length > 0 ? memberOf.join(", ") : "None"}</Td>
      <Td>
        <div className="flex flex-wrap justify-end gap-2">
          <Button variant="secondary" aria-label={`Change role of ${user.displayName}`} onClick={onChangeRole}>
            Change role
          </Button>
          {user.isActive ? (
            <Button variant="secondary" aria-label={`Deactivate ${user.displayName}`} onClick={onDeactivate}>
              Deactivate
            </Button>
          ) : (
            <Button variant="secondary" aria-label={`Reactivate ${user.displayName}`} disabled={reactivateUser.isPending} onClick={() => reactivateUser.mutate(user.id)}>
              Reactivate
            </Button>
          )}
        </div>
        {reactivateError ? (
          <p role="alert" className="pt-1 text-right text-caption text-text-danger">
            {reactivateError}
          </p>
        ) : null}
      </Td>
    </Tr>
  );
}

export function UsersTab() {
  const { user: me } = useAuth();
  const users = useUsers();
  const teams = useTeams();
  const { deactivateUser } = useAdminMutations();
  const [creating, setCreating] = useState(false);
  const [roleFor, setRoleFor] = useState<User | null>(null);
  const [deactivating, setDeactivating] = useState<User | null>(null);
  const deactivateProblem = deactivateUser.isError ? toProblemView(deactivateUser.error, []).form : undefined;

  function closeDeactivate() {
    setDeactivating(null);
    deactivateUser.reset();
  }

  return (
    <section className="flex flex-col gap-4" aria-label="Users">
      <div className="flex justify-end">
        <Button onClick={() => setCreating(true)}>New user</Button>
      </div>
      <QueryGate query={users} what="users">
        {(list) => (
          <Table caption="Users">
            <THead>
              <Th>Display name</Th>
              <Th>Email</Th>
              <Th>Role</Th>
              <Th>Status</Th>
              <Th>Teams</Th>
              <Th className="text-right">Actions</Th>
            </THead>
            <tbody>
              {list.map((u) => (
                <UserRow
                  key={u.id}
                  user={u}
                  teams={teams.data?.items ?? []}
                  isSelf={u.id === me?.id}
                  onChangeRole={() => setRoleFor(u)}
                  onDeactivate={() => setDeactivating(u)}
                />
              ))}
            </tbody>
          </Table>
        )}
      </QueryGate>
      <CreateUserDialog open={creating} onClose={() => setCreating(false)} />
      {roleFor ? <ChangeRoleDialog key={roleFor.id} user={roleFor} isSelf={roleFor.id === me?.id} onClose={() => setRoleFor(null)} /> : null}
      <ConfirmDialog
        open={deactivating !== null}
        title="Deactivate user?"
        message={`${deactivating?.displayName ?? "The user"} will not be able to sign in and their sessions are revoked. You can reactivate them later.`}
        warning={deactivating && deactivating.id === me?.id ? SELF_DEACTIVATE_WARNING : undefined}
        confirmLabel="Deactivate"
        pending={deactivateUser.isPending}
        error={deactivateProblem}
        onCancel={closeDeactivate}
        onConfirm={() => deactivating && deactivateUser.mutate(deactivating.id, { onSuccess: closeDeactivate })}
      />
    </section>
  );
}
