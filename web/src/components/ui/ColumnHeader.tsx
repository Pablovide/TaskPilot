import type { HTMLAttributes } from "react";
import { cx } from "./cx";

export interface ColumnHeaderProps extends HTMLAttributes<HTMLDivElement> {
  title: string;
  count: number;
}

export function ColumnHeader({ title, count, className, ...props }: ColumnHeaderProps) {
  return (
    <div className={cx("flex items-center gap-2", className)} {...props}>
      <span aria-hidden="true" className="size-2 rounded-full bg-text-muted" />
      <h2 className="text-heading-sm text-text-primary">{title}</h2>
      <span className="rounded-sm bg-bg-muted px-1.5 text-caption-medium text-text-secondary">
        <span className="sr-only">{`${count} tasks`}</span>
        <span aria-hidden="true">{count}</span>
      </span>
    </div>
  );
}
