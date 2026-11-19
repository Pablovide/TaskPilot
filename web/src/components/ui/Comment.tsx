import type { HTMLAttributes, ReactNode } from "react";
import { Avatar } from "./Avatar";
import { Badge } from "./Badge";
import { cx } from "./cx";

export interface CommentProps extends HTMLAttributes<HTMLElement> {
  author: string;
  /** Agent comments are violet with the sparkle avatar. */
  authorKind: "human" | "agent";
  initials?: string;
  /** Secondary meta, e.g. "reviewer · 4h ago". */
  meta?: string;
  /** Tag next to the author, e.g. "Refinement question 1/2". */
  tag?: string;
  /** Optional row under the bubble (Reply / Edit buttons). */
  actions?: ReactNode;
  children: ReactNode;
}

export function Comment({ author, authorKind, initials, meta, tag, actions, className, children, ...props }: CommentProps) {
  const agent = authorKind === "agent";
  return (
    <article className={cx("flex gap-3", className)} {...props}>
      <Avatar kind={authorKind} size="md" initials={initials} label={author} />
      <div className="flex min-w-0 flex-1 flex-col gap-1">
        <header className="flex flex-wrap items-center gap-2 text-caption">
          <span className={cx("text-caption-medium", agent ? "text-text-agent" : "text-text-primary")}>{author}</span>
          {agent ? <Badge tone="agent">AI</Badge> : null}
          {meta ? <span className="text-text-muted">{meta}</span> : null}
          {tag ? <span className="text-text-muted">{tag}</span> : null}
        </header>
        <div
          className={cx(
            "rounded-lg border px-3 py-2 text-body-md text-text-primary",
            agent ? "border-border-agent bg-bg-agent-subtle" : "border-border-default bg-bg-surface",
          )}
        >
          {children}
        </div>
        {actions ? <div className="flex items-center gap-2">{actions}</div> : null}
      </div>
    </article>
  );
}
