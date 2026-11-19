"use client";

import { useState, type FormEvent } from "react";
import { Button, Input } from "@/components/ui";
import { useAdminMutations } from "@/lib/api/admin";
import { toProblemView } from "@/lib/api/problem";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";

const FIELDS = ["name", "key", "description"] as const;

function CreateProjectForm({ onClose }: { onClose: () => void }) {
  const { createProject } = useAdminMutations();
  const [name, setName] = useState("");
  const [key, setKey] = useState("");
  const [description, setDescription] = useState("");
  const problem = createProject.isError ? toProblemView(createProject.error, FIELDS) : undefined;

  function onSubmit(event: FormEvent) {
    event.preventDefault();
    createProject.mutate({ name: name.trim(), key, description: description.trim() || null }, { onSuccess: onClose });
  }

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-4">
      <Input label="Name" name="name" autoComplete="off" required maxLength={100} className="w-full" value={name} onChange={(e) => setName(e.target.value)} error={problem?.fields.name} />
      <Input
        label="Key"
        name="key"
        autoComplete="off"
        required
        minLength={2}
        maxLength={10}
        className="w-full"
        hint="2 to 10 uppercase letters (A-Z). It cannot be changed later."
        value={key}
        onChange={(e) => setKey(e.target.value)}
        error={problem?.fields.key}
      />
      <div className="flex flex-col gap-1">
        <label htmlFor="new-project-description" className="text-caption-medium text-text-secondary">
          Description
        </label>
        <textarea
          id="new-project-description"
          name="description"
          rows={3}
          maxLength={4000}
          value={description}
          onChange={(e) => setDescription(e.target.value)}
          aria-invalid={problem?.fields.description ? true : undefined}
          aria-describedby={problem?.fields.description ? "new-project-description-error" : undefined}
          className="w-full rounded-md border border-border-strong bg-bg-surface px-3 py-2 text-body-md text-text-primary placeholder:text-text-muted focus:border-border-focus focus-ring"
        />
        {problem?.fields.description ? (
          <p id="new-project-description-error" className="text-caption text-text-danger">
            {problem.fields.description}
          </p>
        ) : null}
      </div>
      <FormMessage message={problem?.form} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={createProject.isPending}>
          {createProject.isPending ? "Creating…" : "Create project"}
        </Button>
      </DialogActions>
    </form>
  );
}

export function CreateProjectDialog({ open, onClose }: { open: boolean; onClose: () => void }) {
  return (
    <Dialog open={open} onClose={onClose} title="New project" description="A new project starts with no team access; grant it from Admin.">
      <CreateProjectForm onClose={onClose} />
    </Dialog>
  );
}
