import type { HTMLAttributes } from "react";
import { cx } from "./cx";

export type BadgeTone = "neutral" | "brand" | "agent" | "success" | "warning" | "danger";

export interface BadgeProps extends HTMLAttributes<HTMLSpanElement> {
  tone?: BadgeTone;
}

const tones: Record<BadgeTone, string> = {
  neutral: "bg-bg-subtle text-text-secondary border-border-default",
  brand: "bg-bg-brand-subtle text-text-brand border-border-focus",
  agent: "bg-bg-agent-subtle text-text-agent border-border-agent",
  success: "bg-bg-success-subtle text-text-success border-transparent",
  warning: "bg-bg-warning-subtle text-text-warning border-transparent",
  danger: "bg-bg-danger-subtle text-text-danger border-bg-danger",
};

export function Badge({ tone = "neutral", className, ...props }: BadgeProps) {
  return (
    <span
      className={cx(
        "inline-flex items-center rounded-sm border px-1.5 py-0.5 text-caption-medium",
        tones[tone],
        className,
      )}
      {...props}
    />
  );
}
