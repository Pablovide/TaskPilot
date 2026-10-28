import type { HTMLAttributes } from "react";
import { cx } from "./cx";

export type PipelineStageStatus = "done" | "running" | "pending" | "blocked";

export interface PipelineStageProps extends HTMLAttributes<HTMLDivElement> {
  /** Agent stage name: Planner, Architect, Implementer, Reviewer, Tester. */
  name: string;
  status: PipelineStageStatus;
  /** Status caption; defaults to the status word. */
  detail?: string;
}

const styles: Record<PipelineStageStatus, string> = {
  done: "border-border-default bg-bg-success-subtle text-text-success",
  running: "border-border-agent bg-bg-agent-subtle text-text-agent",
  pending: "border-border-default bg-bg-subtle text-text-muted",
  blocked: "border-bg-danger bg-bg-danger-subtle text-text-danger",
};

/** Pipeline stages are never assignees: no Avatar, only status. */
export function PipelineStage({ name, status, detail, className, ...props }: PipelineStageProps) {
  return (
    <div
      className={cx("flex w-40 flex-col gap-0.5 rounded-md border px-3 py-2", styles[status], className)}
      {...props}
    >
      <span className="text-body-sm font-medium text-text-primary">{name}</span>
      <span className="text-caption">{detail ?? status}</span>
    </div>
  );
}
