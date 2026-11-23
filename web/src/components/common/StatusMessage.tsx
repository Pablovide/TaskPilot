"use client";

import { createContext, useCallback, useContext, useEffect, useMemo, useRef, useState, type ReactNode } from "react";
import { cx } from "@/components/ui";

export type StatusTone = "info" | "success" | "warning" | "danger";

export interface ShowOptions {
  tone?: StatusTone;
}

export interface StatusMessageApi {
  /** Shows a short, non-blocking message in the live region. It dismisses itself after a few seconds. */
  show: (text: string, options?: ShowOptions) => void;
}

interface Item {
  id: number;
  text: string;
  tone: StatusTone;
}

const StatusMessageContext = createContext<StatusMessageApi | null>(null);

const AUTO_DISMISS_MS = 8000;
const MAX_VISIBLE = 3;

const tones: Record<StatusTone, string> = {
  info: "border-border-strong bg-bg-surface text-text-primary",
  success: "border-text-success bg-bg-success-subtle text-text-success",
  warning: "border-text-warning bg-bg-warning-subtle text-text-warning",
  danger: "border-bg-danger bg-bg-danger-subtle text-text-danger",
};

/**
 * One provider for the whole app (mounted in the (app) layout, so a message survives `router.push`) and the live regions that
 * render it. Polite messages go to a `role="status"` region, danger messages to a `role="alert"` one. No motion is used.
 */
export function StatusMessageProvider({ children }: { children: ReactNode }) {
  const [items, setItems] = useState<Item[]>([]);
  const nextId = useRef(0);
  const timers = useRef(new Map<number, ReturnType<typeof setTimeout>>());

  const dismiss = useCallback((id: number) => {
    const timer = timers.current.get(id);
    if (timer) clearTimeout(timer);
    timers.current.delete(id);
    setItems((current) => current.filter((i) => i.id !== id));
  }, []);

  const show = useCallback(
    (text: string, options?: ShowOptions) => {
      const id = nextId.current++;
      setItems((current) => [...current, { id, text, tone: options?.tone ?? "info" }].slice(-MAX_VISIBLE));
      timers.current.set(id, setTimeout(() => dismiss(id), AUTO_DISMISS_MS));
    },
    [dismiss],
  );

  useEffect(() => {
    const active = timers.current;
    return () => active.forEach((t) => clearTimeout(t));
  }, []);

  const api = useMemo<StatusMessageApi>(() => ({ show }), [show]);

  function renderItem(item: Item) {
    return (
      <div
        key={item.id}
        className={cx("pointer-events-auto flex items-start gap-3 rounded-lg border px-4 py-3 text-body-md shadow-md", tones[item.tone])}
      >
        <p className="min-w-0 flex-1">{item.text}</p>
        <button
          type="button"
          aria-label="Dismiss message"
          onClick={() => dismiss(item.id)}
          className="focus-ring -my-1 -mr-2 rounded-md px-2 py-1 text-body-md-medium tp-hover:bg-bg-subtle"
        >
          ×
        </button>
      </div>
    );
  }

  return (
    <StatusMessageContext.Provider value={api}>
      {children}
      <div className="pointer-events-none fixed inset-x-6 bottom-6 z-50 flex flex-col gap-2 sm:left-auto sm:w-96">
        <div role="status" aria-live="polite" className="flex flex-col gap-2">
          {items.filter((i) => i.tone !== "danger").map(renderItem)}
        </div>
        <div role="alert" className="flex flex-col gap-2">
          {items.filter((i) => i.tone === "danger").map(renderItem)}
        </div>
      </div>
    </StatusMessageContext.Provider>
  );
}

export function useStatusMessage(): StatusMessageApi {
  const api = useContext(StatusMessageContext);
  if (!api) throw new Error("useStatusMessage must be used inside <StatusMessageProvider> (mounted in the (app) layout).");
  return api;
}
