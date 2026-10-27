import type { ReactNode } from "react";

export function PageHeader({ crumb, title, actions }: { crumb: string; title: string; actions?: ReactNode }) {
  return (
    <header className="flex items-center justify-between gap-4">
      <div className="flex flex-col gap-1">
        <p className="text-caption text-text-muted">{crumb}</p>
        <h1 className="text-heading-xl text-text-primary">{title}</h1>
      </div>
      {actions ? <div className="flex items-start gap-2">{actions}</div> : null}
    </header>
  );
}

export const LATER = "Available in a later iteration";

/** Visually hidden description target for buttons of not-built actions (D1). */
export function LaterNote({ id }: { id: string }) {
  return (
    <span id={id} className="sr-only">
      {LATER}
    </span>
  );
}
