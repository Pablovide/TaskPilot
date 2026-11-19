"use client";

import { useState, type RefObject } from "react";
import { AssigneePicker } from "@/components/common/AssigneePicker";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";
import { Button } from "@/components/ui";
import type { ProjectMember } from "@/lib/api/types";

export interface AssignDialogProps {
  projectId: string;
  /** Task key of the card being started, or null when closed. */
  taskKey: string | null;
  onConfirm: (member: ProjectMember) => void;
  onCancel: () => void;
  /** AssignTask in flight (the dialog stays open and locked). */
  pending: boolean;
  /** Inline error of a failed assignment; the dialog stays open. */
  error?: string;
  returnFocusRef?: RefObject<HTMLElement | null>;
}

/** ToDo -> Doing on a card without assignee (F3, C10): choose a human, assign, then the move continues. Cancel leaves the card. */
export function AssignDialog({ projectId, taskKey, onConfirm, onCancel, pending, error, returnFocusRef }: AssignDialogProps) {
  return (
    <Dialog
      open={taskKey !== null}
      onClose={onCancel}
      title={`Assign ${taskKey ?? ""}`}
      description="A task needs an assignee before it can move to Doing. Choose who will work on it."
      returnFocusRef={returnFocusRef}
    >
      <AssignForm projectId={projectId} onConfirm={onConfirm} onCancel={onCancel} pending={pending} error={error} />
    </Dialog>
  );
}

function AssignForm({
  projectId,
  onConfirm,
  onCancel,
  pending,
  error,
}: Pick<AssignDialogProps, "projectId" | "onConfirm" | "onCancel" | "pending" | "error">) {
  const [member, setMember] = useState<ProjectMember | null>(null);
  return (
    <form
      className="flex flex-col gap-4"
      onSubmit={(e) => {
        e.preventDefault();
        if (member && !pending) onConfirm(member);
      }}
    >
      <FormMessage message={error} />
      <AssigneePicker projectId={projectId} value={member?.id ?? null} onChange={setMember} disabled={pending} />
      <DialogActions>
        <Button variant="secondary" onClick={onCancel} disabled={pending}>
          Cancel
        </Button>
        <Button type="submit" disabled={!member || pending}>
          {pending ? "Assigning…" : "Assign and move to Doing"}
        </Button>
      </DialogActions>
    </form>
  );
}
