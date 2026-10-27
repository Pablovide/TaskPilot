import type { HTMLAttributes } from "react";
import { cx } from "./cx";
import { SparkleIcon } from "./icons";

export type AvatarKind = "human" | "agent" | "unassigned";
export type AvatarSize = "sm" | "md";

export interface AvatarProps extends HTMLAttributes<HTMLSpanElement> {
  kind?: AvatarKind;
  size?: AvatarSize;
  /** Initials for a human ("PV"). Ignored for agent / unassigned. */
  initials?: string;
  /** Accessible name; defaults per kind. */
  label?: string;
}

const sizes: Record<AvatarSize, string> = {
  sm: "size-6 text-overline",
  md: "size-8 text-caption-medium",
};

const kinds: Record<AvatarKind, string> = {
  human: "bg-bg-muted text-text-secondary",
  agent: "bg-bg-agent text-text-inverse",
  unassigned: "border border-dashed border-border-strong text-text-muted",
};

function defaultName(kind: AvatarKind, initials?: string) {
  if (kind === "agent") return "AI Agent";
  if (kind === "unassigned") return "Unassigned";
  return initials;
}

export function Avatar({ kind = "human", size = "sm", initials, label, className, ...props }: AvatarProps) {
  return (
    <span
      role="img"
      aria-label={label ?? defaultName(kind, initials)}
      className={cx("inline-flex shrink-0 items-center justify-center rounded-full", sizes[size], kinds[kind], className)}
      {...props}
    >
      {kind === "agent" ? (
        <SparkleIcon className={size === "sm" ? "size-3" : "size-4"} />
      ) : kind === "human" ? (
        <span aria-hidden="true">{initials}</span>
      ) : null}
    </span>
  );
}
