"use client";

import { Button } from "@/components/ui";
import { Dialog, DialogActions } from "./Dialog";
import { FormMessage } from "./FormMessage";

export interface ConfirmDialogProps {
  open: boolean;
  title: string;
  /** What will happen, in plain words; `warning` is an extra consequence line (e.g. self-demotion, B10). */
  message: string;
  warning?: string;
  confirmLabel: string;
  pending?: boolean;
  error?: string;
  onConfirm: () => void;
  onCancel: () => void;
}

/** Confirmation step for destructive admin actions (deactivate, demote an admin). Cancel is the first, autofocused control. */
export function ConfirmDialog({ open, title, message, warning, confirmLabel, pending, error, onConfirm, onCancel }: ConfirmDialogProps) {
  return (
    <Dialog open={open} onClose={onCancel} title={title} description={message}>
      {warning ? (
        <p className="rounded-md border border-border-default bg-bg-warning-subtle px-3 py-2 text-body-md text-text-warning">{warning}</p>
      ) : null}
      <FormMessage message={error} />
      <DialogActions>
        <Button variant="secondary" autoFocus onClick={onCancel}>
          Cancel
        </Button>
        <Button variant="danger" disabled={pending} onClick={onConfirm}>
          {pending ? "Working…" : confirmLabel}
        </Button>
      </DialogActions>
    </Dialog>
  );
}
