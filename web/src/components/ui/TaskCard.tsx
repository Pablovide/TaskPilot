import Link from "next/link";
import type { ComponentProps, HTMLAttributes, ReactNode } from "react";
import { Avatar, type AvatarKind } from "./Avatar";
import { Badge, type BadgeTone } from "./Badge";
import { cx } from "./cx";
import { LinkIcon } from "./icons";

export type TaskCardVariant = "default" | "agent" | "blocked" | "dragging";

export interface TaskCardProps extends HTMLAttributes<HTMLElement> {
  /** Task key, e.g. "TP-12". */
  taskKey: string;
  title: string;
  /** Story score; null renders "Score —". */
  score: number | null;
  assigneeKind: AvatarKind;
  /** Display name ("Ana R.", "AI Agent", "Unassigned"). */
  assigneeName: string;
  /** Initials shown in the human avatar. */
  assigneeInitials?: string;
  variant?: TaskCardVariant;
  /** Status tag, e.g. "Reviewer · 2/3", "Done". */
  status?: string;
  statusTone?: BadgeTone;
  /** When set, the title is a link and the whole card is its click target (one interactive element). */
  href?: string;
  /** Extra props for the title link (ref, aria-*, draggable): the board makes the link the keyboard drag handle. Ignored without `href`. */
  linkProps?: Omit<ComponentProps<typeof Link>, "href" | "className" | "children">;
  /** Outgoing + incoming links; the footer link indicator shows when > 0 (code-only addition, ADR 0092). */
  linkCount?: number;
  /** Incoming `Blocks` links whose source is not Done; the "Blocked by n" tag shows when > 0. */
  blockedByOpen?: number;
  /** Extra footer content. */
  children?: ReactNode;
}

const variants: Record<TaskCardVariant, string> = {
  default: "border-border-default shadow-sm",
  agent: "border-border-default shadow-sm",
  blocked: "border-bg-danger shadow-sm",
  dragging: "border-border-focus shadow-md",
};

function defaultTone(variant: TaskCardVariant, agent: boolean): BadgeTone {
  if (variant === "blocked") return "danger";
  return agent ? "agent" : "neutral";
}

export function TaskCard({
  taskKey,
  title,
  score,
  assigneeKind,
  assigneeName,
  assigneeInitials,
  variant = "default",
  status,
  statusTone,
  href,
  linkProps,
  linkCount = 0,
  blockedByOpen = 0,
  className,
  children,
  ...props
}: TaskCardProps) {
  const agent = assigneeKind === "agent";
  return (
    <article
      className={cx(
        "flex w-62 max-w-full flex-col gap-2 rounded-lg border bg-bg-surface p-3",
        href && "relative tp-hover:bg-bg-subtle has-focus-visible:outline-2 has-focus-visible:outline-offset-2 has-focus-visible:outline-border-focus",
        variants[variant],
        className,
      )}
      {...props}
    >
      <div className="flex items-center justify-between">
        <span className="font-mono text-mono-sm text-text-muted">{taskKey}</span>
        <Badge>{score === null ? "Score —" : `Score ${score}`}</Badge>
      </div>
      <h3 className="text-body-md-medium text-text-primary">
        {href ? (
          <Link {...linkProps} href={href} className="outline-none after:absolute after:inset-0 after:rounded-lg">
            {title}
          </Link>
        ) : (
          title
        )}
      </h3>
      <div className="flex flex-wrap items-center justify-between gap-2">
        <div className="flex min-w-0 max-w-full shrink-0 items-center gap-2">
          <Avatar kind={assigneeKind} initials={assigneeInitials} label={assigneeName} />
          <span className={cx("truncate text-body-sm", agent ? "text-text-agent" : "text-text-secondary")}>
            {assigneeName}
          </span>
        </div>
        {status ? <Badge tone={statusTone ?? defaultTone(variant, agent)}>{status}</Badge> : null}
      </div>
      {linkCount > 0 || blockedByOpen > 0 ? (
        <div className="flex flex-wrap items-center gap-2 text-caption text-text-muted">
          {linkCount > 0 ? (
            <span className="inline-flex items-center gap-1">
              <LinkIcon className="size-3.5" />
              <span aria-hidden="true">{linkCount}</span>
              <span className="sr-only">{linkCount === 1 ? "1 link" : `${linkCount} links`}</span>
            </span>
          ) : null}
          {blockedByOpen > 0 ? <Badge tone="warning">Blocked by {blockedByOpen}</Badge> : null}
        </div>
      ) : null}
      {children}
    </article>
  );
}
