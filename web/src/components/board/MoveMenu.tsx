"use client";

import { useEffect, useId, useLayoutEffect, useRef, useState, type KeyboardEvent } from "react";
import { createPortal } from "react-dom";
import { useStatusMessage } from "@/components/common/StatusMessage";
import { cx } from "@/components/ui";
import type { TaskCard, TaskStatus } from "@/lib/api/types";
import { COLUMN_ORDER, canDrop } from "@/lib/board/transitions";
import { COLUMN_TITLES } from "./model";

export interface MoveMenuProps {
  card: TaskCard;
  onMove: (to: TaskStatus) => void;
  disabled?: boolean;
}

/**
 * "Move to..." menu button (F10): the non-drag alternative. WAI-ARIA menu button pattern: Enter / Space / ArrowDown open it on the
 * first item, ArrowUp opens it on the last, arrows / Home / End move, Enter / Space choose, Escape closes and returns focus to the
 * button, Tab closes. Items for moves the rules refuse stay in the menu (aria-disabled, focusable) with the reason as text.
 * The popup is portalled and fixed-positioned so the scrolling column cannot clip it.
 */
export function MoveMenu({ card, onMove, disabled }: MoveMenuProps) {
  const [open, setOpen] = useState(false);
  const [pos, setPos] = useState<{ top: number; left: number } | null>(null);
  const [active, setActive] = useState(0);
  const buttonRef = useRef<HTMLButtonElement>(null);
  const menuRef = useRef<HTMLDivElement>(null);
  const itemRefs = useRef<(HTMLButtonElement | null)[]>([]);
  const menuId = useId();
  const status = useStatusMessage();

  const targets = COLUMN_ORDER.filter((status) => status !== card.status).map((status) => ({
    status,
    result: canDrop(card, status),
  }));

  function openMenu(focusIndex: number) {
    const rect = buttonRef.current?.getBoundingClientRect();
    if (!rect) return;
    setPos({ top: rect.bottom + 4, left: Math.max(rect.right - 192, 8) });
    setActive(focusIndex < 0 ? targets.length - 1 : focusIndex);
    setOpen(true);
  }

  // DECISION (lead, review 1 #2): flip the menu above its button when it would run past the bottom of the viewport (cards low in
  // a column), clamped to the viewport; measured before paint so it never flashes in the wrong place.
  useLayoutEffect(() => {
    if (!open || !pos || !menuRef.current || !buttonRef.current) return;
    const height = menuRef.current.offsetHeight;
    if (pos.top + height <= window.innerHeight - 8) return;
    const above = buttonRef.current.getBoundingClientRect().top - 4 - height;
    const top = Math.max(8, above);
    if (top !== pos.top) setPos({ ...pos, top });
  }, [open, pos]);

  function close(returnFocus: boolean) {
    setOpen(false);
    if (returnFocus) buttonRef.current?.focus();
  }

  useEffect(() => {
    if (open) itemRefs.current[active]?.focus();
  }, [open, active]);

  useEffect(() => {
    if (!open) return;
    const dismiss = (event: Event) => {
      if (event.target instanceof Node && (buttonRef.current?.contains(event.target) || itemRefs.current.some((i) => i?.contains(event.target as Node)))) return;
      setOpen(false);
    };
    const hide = () => setOpen(false);
    document.addEventListener("pointerdown", dismiss);
    window.addEventListener("resize", hide);
    document.addEventListener("scroll", hide, true);
    return () => {
      document.removeEventListener("pointerdown", dismiss);
      window.removeEventListener("resize", hide);
      document.removeEventListener("scroll", hide, true);
    };
  }, [open]);

  function onButtonKey(event: KeyboardEvent) {
    if (event.key === "ArrowDown") {
      event.preventDefault();
      openMenu(0);
    } else if (event.key === "ArrowUp") {
      event.preventDefault();
      openMenu(-1);
    }
  }

  function choose(index: number) {
    const target = targets[index];
    if (!target) return;
    if (!target.result.ok) {
      // Review 1 #7c: a refused item says why instead of doing nothing silently.
      status.show(`${card.key} cannot move to ${COLUMN_TITLES[target.status]}: ${target.result.reason}.`);
      return;
    }
    close(true); // focus first so a dialog opened by the move returns focus here
    onMove(target.status);
  }

  function onItemKey(event: KeyboardEvent, index: number) {
    const last = targets.length - 1;
    const next =
      event.key === "ArrowDown" ? (index === last ? 0 : index + 1)
      : event.key === "ArrowUp" ? (index === 0 ? last : index - 1)
      : event.key === "Home" ? 0
      : event.key === "End" ? last
      : null;
    if (next !== null) {
      event.preventDefault();
      setActive(next);
    } else if (event.key === "Escape") {
      event.preventDefault();
      event.stopPropagation();
      close(true);
    } else if (event.key === "Tab") {
      setOpen(false);
    } else if (event.key === "Enter" || event.key === " ") {
      event.preventDefault();
      choose(index);
    }
  }

  // DECISION (lead, review 1 #9): no menu when every target is refused (Done cards; a blocked Backlog card): nothing to offer, and
  // the card keeps the design's height.
  if (targets.every((t) => !t.result.ok)) return null;

  return (
    <>
      <button
        ref={buttonRef}
        type="button"
        aria-haspopup="menu"
        aria-expanded={open}
        aria-controls={open ? menuId : undefined}
        aria-label={`Move ${card.key} to…`}
        disabled={disabled}
        onPointerDown={(e) => e.stopPropagation()} // a press on the button is never the start of a drag
        onClick={() => (open ? close(false) : openMenu(0))}
        onKeyDown={onButtonKey}
        className={cx(
          "focus-ring relative z-10 rounded-md px-2 py-0.5 text-caption-medium text-text-secondary tp-hover:bg-bg-muted",
          "disabled:cursor-not-allowed disabled:text-text-disabled",
        )}
      >
        Move to…
      </button>
      {open && pos
        ? createPortal(
            <div
              ref={menuRef}
              id={menuId}
              role="menu"
              aria-label={`Move ${card.key} to`}
              style={{ top: pos.top, left: pos.left }}
              className="fixed z-40 flex w-48 flex-col rounded-lg border border-border-default bg-bg-surface p-1 shadow-lg"
            >
              {targets.map(({ status, result }, i) => (
                <button
                  key={status}
                  ref={(el) => {
                    itemRefs.current[i] = el;
                  }}
                  type="button"
                  role="menuitem"
                  tabIndex={i === active ? 0 : -1}
                  aria-disabled={result.ok ? undefined : true}
                  onKeyDown={(e) => onItemKey(e, i)}
                  onClick={() => choose(i)}
                  className={cx(
                    "focus-ring flex items-center justify-between gap-3 rounded-md px-3 py-2 text-left text-body-md",
                    result.ok
                      ? "text-text-primary tp-hover:bg-bg-subtle"
                      : "cursor-not-allowed text-text-disabled",
                  )}
                >
                  <span>{COLUMN_TITLES[status]}</span>
                  {result.ok ? null : <span className="text-caption">{result.reason}</span>}
                </button>
              ))}
            </div>,
            document.body,
          )
        : null}
    </>
  );
}
