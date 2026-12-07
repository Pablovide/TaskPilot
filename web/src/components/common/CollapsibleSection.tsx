"use client";

import { useEffect, useId, useState, type ReactNode } from "react";
import { cx } from "@/components/ui";
import { useAuth } from "@/lib/auth/AuthProvider";
import { OPEN_SECTION_EVENT, isCountSection, sectionStorageKey, type SectionId } from "@/lib/sections";

function readStored(key: string | null): boolean | null {
  if (!key) return null;
  try {
    const value = window.localStorage.getItem(key);
    return value === "1" ? true : value === "0" ? false : null;
  } catch {
    return null;
  }
}

function store(key: string | null, open: boolean) {
  if (!key) return;
  try {
    window.localStorage.setItem(key, open ? "1" : "0");
  } catch {
    // Storage blocked or full: the choice lasts for this page only.
  }
}

/**
 * DECISION: the default is latched, so a section never collapses under the user: a condition (Backlog, run active, Review) only
 * ever opens it, and a list section keeps the answer of its first loaded count. The user's own choice (stored) always wins.
 */
function useSectionOpen(sectionId: SectionId, defaultOpen: boolean | undefined) {
  const { user } = useAuth();
  const key = user ? sectionStorageKey(user.id, sectionId) : null;
  const [choice, setChoice] = useState<boolean | null>(() => readStored(key));
  const [latched, setLatched] = useState<boolean | undefined>(undefined);
  const [forced, setForced] = useState(false);
  // State adjusted during render (React's "you might not need an effect" pattern).
  const latch = isCountSection(sectionId)
    ? latched === undefined && defaultOpen !== undefined
    : defaultOpen === true && latched !== true;
  if (latch) setLatched(defaultOpen);

  useEffect(() => {
    const onOpen = (e: Event) => {
      if ((e as CustomEvent<SectionId>).detail === sectionId) setForced(true);
    };
    window.addEventListener(OPEN_SECTION_EVENT, onOpen);
    return () => window.removeEventListener(OPEN_SECTION_EVENT, onOpen);
  }, [sectionId]);

  const open = forced || (choice ?? latched ?? defaultOpen ?? false);
  const toggle = () => {
    setForced(false);
    setChoice(!open);
    store(key, !open);
  };
  return { open, toggle };
}

export interface CollapsibleSectionProps {
  sectionId: SectionId;
  title: string;
  /** Count or status after the title: "(12)", "· Reviewing 2/3". */
  hint?: string;
  /** See `sectionDefaults`. */
  defaultOpen: boolean | undefined;
  /** Header content outside the toggle button; shown also while collapsed (badges, actions, live regions). */
  aside?: ReactNode;
  /** "side": the overline heading of the side panel. */
  variant?: "main" | "side";
  className?: string;
  /** Not rendered while collapsed. */
  children: ReactNode;
}

/** F1: one collapsible section: `<h2><button aria-expanded aria-controls>`; Enter / Space toggle (native button). */
export function CollapsibleSection({
  sectionId,
  title,
  hint,
  defaultOpen,
  aside,
  variant = "main",
  className,
  children,
}: CollapsibleSectionProps) {
  const { open, toggle } = useSectionOpen(sectionId, defaultOpen);
  const base = useId();
  const titleId = `${base}-title`;
  const contentId = `${base}-content`;
  const side = variant === "side";
  return (
    <section aria-labelledby={titleId} data-section={sectionId} className={cx("flex flex-col gap-3", className)}>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <h2 className={side ? "text-overline uppercase text-text-muted" : "text-heading-sm text-text-primary"}>
          <button
            type="button"
            aria-expanded={open}
            aria-controls={contentId}
            onClick={toggle}
            className={cx("focus-ring flex items-center gap-2 rounded-sm text-left", side && "uppercase")}
          >
            <svg
              viewBox="0 0 16 16"
              aria-hidden="true"
              fill="none"
              stroke="currentColor"
              strokeWidth="2"
              className={cx("size-4 shrink-0", open && "rotate-90")}
            >
              <path d="M6 3l5 5-5 5" />
            </svg>
            <span id={titleId}>{title}</span>
            {hint ? <span className="text-text-muted">{hint}</span> : null}
          </button>
        </h2>
        {aside}
      </div>
      <div id={contentId} hidden={!open}>
        {open ? <div className="flex flex-col gap-3">{children}</div> : null}
      </div>
    </section>
  );
}
