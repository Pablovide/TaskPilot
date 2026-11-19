"use client";

import { useState, type FormEvent } from "react";
import { Button, Input } from "@/components/ui";
import { useAdminMutations } from "@/lib/api/admin";
import { toProblemView } from "@/lib/api/problem";
import type { Role } from "@/lib/api/types";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Select } from "@/components/common/Select";

const FIELDS = ["email", "displayName", "password", "role"] as const;

function CreateUserForm({ onClose }: { onClose: () => void }) {
  const { createUser } = useAdminMutations();
  const [email, setEmail] = useState("");
  const [displayName, setDisplayName] = useState("");
  const [password, setPassword] = useState("");
  const [role, setRole] = useState<Role>("Member");
  const problem = createUser.isError ? toProblemView(createUser.error, FIELDS) : undefined;

  function onSubmit(event: FormEvent) {
    event.preventDefault();
    createUser.mutate({ email: email.trim(), displayName: displayName.trim(), password, role }, { onSuccess: onClose });
  }

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-4">
      <Input label="Email" type="email" name="email" autoComplete="off" required className="w-full" value={email} onChange={(e) => setEmail(e.target.value)} error={problem?.fields.email} />
      <Input label="Display name" name="displayName" autoComplete="off" required maxLength={100} className="w-full" value={displayName} onChange={(e) => setDisplayName(e.target.value)} error={problem?.fields.displayName} />
      <Input
        label="Initial password"
        type="password"
        name="password"
        autoComplete="new-password"
        required
        minLength={12}
        maxLength={128}
        className="w-full"
        hint="12 to 128 characters."
        value={password}
        onChange={(e) => setPassword(e.target.value)}
        error={problem?.fields.password}
      />
      <Select label="Role" name="role" value={role} onChange={(e) => setRole(e.target.value as Role)} error={problem?.fields.role}>
        <option value="Member">Member</option>
        <option value="Admin">Admin</option>
      </Select>
      <FormMessage message={problem?.form} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={createUser.isPending}>
          {createUser.isPending ? "Creating…" : "Create user"}
        </Button>
      </DialogActions>
    </form>
  );
}

export function CreateUserDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Dialog open={open} onClose={onClose} title="New user" description="The user signs in with this email and initial password.">
      <CreateUserForm onClose={onClose} />
    </Dialog>
  );
}
