"use client";

import { useState, type FormEvent } from "react";
import { Button, Input } from "@/components/ui";
import { useAdminMutations } from "@/lib/api/admin";
import { toProblemView } from "@/lib/api/problem";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";

function CreateTeamForm({ onClose }: { onClose: () => void }) {
  const { createTeam } = useAdminMutations();
  const [name, setName] = useState("");
  const problem = createTeam.isError ? toProblemView(createTeam.error, ["name"]) : undefined;

  function onSubmit(event: FormEvent) {
    event.preventDefault();
    createTeam.mutate({ name: name.trim() }, { onSuccess: onClose });
  }

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-4">
      <Input label="Team name" name="name" autoComplete="off" required maxLength={100} className="w-full" value={name} onChange={(e) => setName(e.target.value)} error={problem?.fields.name} />
      <FormMessage message={problem?.form} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={createTeam.isPending}>
          {createTeam.isPending ? "Creating…" : "Create team"}
        </Button>
      </DialogActions>
    </form>
  );
}

export function CreateTeamDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Dialog open={open} onClose={onClose} title="New team">
      <CreateTeamForm onClose={onClose} />
    </Dialog>
  );
}
