"use client";

import { useEffect, useRef, useState, type KeyboardEvent } from "react";
import { ChangePasswordDialog } from "@/components/admin/ChangePasswordDialog";
import { Avatar } from "@/components/ui";
import { initialsOf, useAuth } from "@/lib/auth/AuthProvider";

const ITEM_CLASS =
  "focus-ring flex h-9 w-full items-center rounded-md px-3 text-body-md text-text-primary tp-hover:bg-bg-subtle";

export function UserMenu() {
  const { user, logout } = useAuth();
  const [open, setOpen] = useState(false);
  const [changingPassword, setChangingPassword] = useState(false);
  const triggerRef = useRef<HTMLButtonElement>(null);
  const itemRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const rootRef = useRef<HTMLDivElement>(null);

  useEffect(() => {
    if (open) itemRefs.current[0]?.focus();
  }, [open]);

  useEffect(() => {
    if (!open) return;
    function onPointer(event: PointerEvent) {
      if (!rootRef.current?.contains(event.target as Node)) setOpen(false);
    }
    document.addEventListener("pointerdown", onPointer);
    return () => document.removeEventListener("pointerdown", onPointer);
  }, [open]);

  function close() {
    setOpen(false);
    triggerRef.current?.focus();
  }

  function onMenuKey(event: KeyboardEvent) {
    const items = itemRefs.current.filter((el): el is HTMLButtonElement => el !== null);
    const at = items.indexOf(document.activeElement as HTMLButtonElement);
    if (event.key === "Escape") {
      event.preventDefault();
      close();
    } else if (event.key === "Tab") {
      setOpen(false);
    } else if (event.key === "ArrowDown") {
      event.preventDefault();
      items[(at + 1) % items.length]?.focus();
    } else if (event.key === "ArrowUp") {
      event.preventDefault();
      items[(at - 1 + items.length) % items.length]?.focus();
    } else if (event.key === "Home") {
      event.preventDefault();
      items[0]?.focus();
    } else if (event.key === "End") {
      event.preventDefault();
      items[items.length - 1]?.focus();
    }
  }

  if (!user) return null;
  return (
    <div ref={rootRef} className="relative">
      <button
        ref={triggerRef}
        type="button"
        aria-haspopup="menu"
        aria-expanded={open}
        onClick={() => setOpen((v) => !v)}
        onKeyDown={(e) => {
          if (e.key === "ArrowDown" || e.key === "ArrowUp") {
            e.preventDefault();
            setOpen(true);
          }
        }}
        className="focus-ring flex w-full items-center gap-2 rounded-md p-2 text-left tp-hover:bg-bg-subtle"
      >
        <Avatar kind="human" size="md" initials={initialsOf(user.displayName)} label={user.displayName} />
        <span className="flex min-w-0 flex-col">
          <span className="truncate text-body-md-medium text-text-primary">{user.displayName}</span>
          <span className="text-caption text-text-muted">{user.role}</span>
        </span>
      </button>
      {open ? (
        <div
          role="menu"
          aria-label="User menu"
          onKeyDown={onMenuKey}
          className="absolute bottom-full left-0 mb-1 w-full rounded-lg border border-border-default bg-bg-surface p-1 shadow-md"
        >
          <button
            ref={(el) => {
              itemRefs.current[0] = el;
            }}
            type="button"
            role="menuitem"
            onClick={() => {
              setOpen(false);
              setChangingPassword(true);
            }}
            className={ITEM_CLASS}
          >
            Change password
          </button>
          <button
            ref={(el) => {
              itemRefs.current[1] = el;
            }}
            type="button"
            role="menuitem"
            onClick={() => void logout()}
            className={ITEM_CLASS}
          >
            Log out
          </button>
        </div>
      ) : null}
      {/* The menu item that opened it unmounts with the menu, so focus returns to the trigger. */}
      <ChangePasswordDialog open={changingPassword} onClose={() => setChangingPassword(false)} returnFocusRef={triggerRef} />
    </div>
  );
}
