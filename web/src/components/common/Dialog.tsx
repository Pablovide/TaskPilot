"use client";

import { useEffect, useId, useRef, type ReactNode, type RefObject } from "react";

export interface DialogProps {
  open: boolean;
  onClose: () => void;
  title: string;
  description?: string;
  children: ReactNode;
  /** Where focus goes on close when the opener no longer exists (e.g. a menu item that unmounted). */
  returnFocusRef?: RefObject<HTMLElement | null>;
}

/** Native modal <dialog>: focus trap, inert page and Escape come from the platform; children mount only while open (forms reset). */
export function Dialog({ open, onClose, title, description, children, returnFocusRef }: DialogProps) {
  const ref = useRef<HTMLDialogElement>(null);
  const opener = useRef<HTMLElement | null>(null);
  const titleId = useId();
  const descriptionId = useId();

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;
    if (open && !dialog.open) {
      opener.current = document.activeElement instanceof HTMLElement ? document.activeElement : null;
      dialog.showModal();
    } else if (!open && dialog.open) {
      dialog.close();
    }
  }, [open]);

  // Unmounted while open (dialogs rendered conditionally by their owner): the close event never fires, so restore focus here.
  useEffect(() => {
    const dialog = ref.current;
    return () => {
      if (dialog?.open && opener.current?.isConnected) opener.current.focus();
    };
  }, []);

  // Escape / dialog.close(): hand focus back to whoever opened it.
  function handleClose() {
    const target = returnFocusRef?.current ?? opener.current;
    if (target?.isConnected) target.focus();
    if (open) onClose();
  }

  return (
    <dialog
      ref={ref}
      aria-labelledby={titleId}
      aria-describedby={description ? descriptionId : undefined}
      onClose={handleClose}
      onCancel={(e) => {
        e.preventDefault(); // let React state decide; handleClose runs via dialog.close()
        onClose();
      }}
      className="m-auto w-full max-w-md rounded-xl border border-border-default bg-bg-surface p-0 text-text-primary shadow-lg backdrop:bg-bg-inverse/40"
    >
      {open ? (
        <div className="flex flex-col gap-4 p-6">
          <div className="flex flex-col gap-1">
            <h2 id={titleId} className="text-heading-lg text-text-primary">
              {title}
            </h2>
            {description ? (
              <p id={descriptionId} className="text-body-md text-text-muted">
                {description}
              </p>
            ) : null}
          </div>
          {children}
        </div>
      ) : null}
    </dialog>
  );
}

/** Right-aligned footer row for dialog buttons. */
export function DialogActions({ children }: { children: ReactNode }) {
  return <div className="flex justify-end gap-2 pt-2">{children}</div>;
}
