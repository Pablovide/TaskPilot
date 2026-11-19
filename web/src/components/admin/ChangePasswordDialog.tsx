"use client";

import { useState, type FormEvent, type RefObject } from "react";
import { Button, Input } from "@/components/ui";
import { changeMyPassword, signOutAfterPasswordChange } from "@/lib/api/admin";
import { toProblemView } from "@/lib/api/problem";
import { useMutation } from "@tanstack/react-query";
import { Dialog, DialogActions } from "@/components/common/Dialog";
import { FormMessage } from "@/components/common/FormMessage";

const FIELDS = ["currentPassword", "newPassword"] as const;

function ChangePasswordForm({ onClose }: { onClose: () => void }) {
  const [current, setCurrent] = useState("");
  const [next, setNext] = useState("");
  const [confirm, setConfirm] = useState("");
  const [mismatch, setMismatch] = useState(false);
  const change = useMutation({ mutationFn: changeMyPassword, onSuccess: signOutAfterPasswordChange });
  const problem = change.isError ? toProblemView(change.error, FIELDS) : undefined;

  function onSubmit(event: FormEvent) {
    event.preventDefault();
    if (next !== confirm) {
      setMismatch(true);
      return;
    }
    setMismatch(false);
    change.mutate({ currentPassword: current, newPassword: next });
  }

  return (
    <form onSubmit={onSubmit} className="flex flex-col gap-4">
      <Input label="Current password" type="password" name="currentPassword" autoComplete="current-password" required className="w-full" value={current} onChange={(e) => setCurrent(e.target.value)} error={problem?.fields.currentPassword} />
      <Input
        label="New password"
        type="password"
        name="newPassword"
        autoComplete="new-password"
        required
        minLength={12}
        maxLength={128}
        className="w-full"
        hint="12 to 128 characters."
        value={next}
        onChange={(e) => setNext(e.target.value)}
        error={problem?.fields.newPassword}
      />
      <Input
        label="Confirm new password"
        type="password"
        name="confirmPassword"
        autoComplete="new-password"
        required
        className="w-full"
        value={confirm}
        onChange={(e) => setConfirm(e.target.value)}
        error={mismatch ? "The passwords do not match." : undefined}
      />
      <FormMessage message={problem?.form} />
      <DialogActions>
        <Button variant="secondary" onClick={onClose}>
          Cancel
        </Button>
        <Button type="submit" disabled={change.isPending || change.isSuccess}>
          {change.isPending ? "Changing…" : "Change password"}
        </Button>
      </DialogActions>
    </form>
  );
}

export function ChangePasswordDialog({
  open,
  onClose,
  returnFocusRef,
}: {
  open: boolean;
  onClose: () => void;
  returnFocusRef?: RefObject<HTMLElement | null>;
}) {
  return (
    <Dialog open={open} onClose={onClose} title="Change password" description="You will be signed out everywhere and must sign in again." returnFocusRef={returnFocusRef}>
      <ChangePasswordForm onClose={onClose} />
    </Dialog>
  );
}
