"use client";

import { CollapsibleSection } from "@/components/common/CollapsibleSection";
import { PullRequestLink } from "@/components/common/PullRequestLink";
import { Avatar, Badge, Button } from "@/components/ui";
import { describeActivity, describeActivityChip, formatAbsoluteTime, formatRelativeTime } from "@/lib/activity";
import { repositoryHost } from "@/lib/api/delivery";
import { useLinkedRepository } from "@/lib/api/repository";
import { useTaskActivity } from "@/lib/api/tasks";
import type { ActivityEntry } from "@/lib/api/types";
import { revealElement, sectionDefaults } from "@/lib/sections";
import { initialsOf } from "@/lib/auth/AuthProvider";

function Entry({ entry, host }: { entry: ActivityEntry; host: string | undefined }) {
  const agent = entry.actor.kind === "Agent";
  const name = agent ? "AI Agent" : entry.actorDisplayName || "Teammate";
  const view = describeActivity(entry);
  const absolute = formatAbsoluteTime(entry.occurredAt);
  // AgentRunFinished carries its tokens in `data` too (C16): the chip falls back to them when the column is empty.
  const usage = entry.tokenUsage ?? view.tokens ?? null;
  const chip = describeActivityChip({ ...entry, tokenUsage: usage });
  return (
    <li className="flex items-start gap-3 text-body-md">
      <Avatar kind={agent ? "agent" : "human"} initials={agent ? undefined : initialsOf(name)} label={name} />
      <div className="flex min-w-0 flex-1 flex-col gap-0.5">
        <p className="text-text-primary">
          <span className={agent ? "text-body-md-medium text-text-agent" : "text-body-md-medium text-text-primary"}>{name}</span>{" "}
          {view.commentId ? (
            <a
              href={`#comment-${view.commentId}`}
              className="focus-ring text-text-brand underline"
              onClick={() => revealElement("comments", `comment-${view.commentId}`)}
            >
              {view.sentence}
            </a>
          ) : (
            view.sentence
          )}
          {view.pullRequest ? (
            <>
              {" · "}
              <PullRequestLink number={view.pullRequest.number} url={view.pullRequest.url} host={host} />
            </>
          ) : null}
          {chip ? (
            <>
              {" "}
              <Badge tone="agent" title={usage ? `${usage.input} in, ${usage.output} out` : undefined}>
                {chip}
              </Badge>
            </>
          ) : null}
        </p>
        <p className="text-caption text-text-muted">
          <time dateTime={entry.occurredAt} title={absolute}>
            {formatRelativeTime(entry.occurredAt)}
          </time>
        </p>
      </div>
    </li>
  );
}

/** Activity timeline (A7): newest first as the API sends it, one avatar + sentence + relative time (absolute in the tooltip) per entry. */
export function ActivityTimeline({ taskId, projectId }: { taskId: string; projectId: string }) {
  const { data, isPending, error, refetch } = useTaskActivity(taskId);
  // The host a pull request link must have; not asked for a task that never had one.
  const host = repositoryHost(useLinkedRepository(projectId, data?.some((e) => e.type === "AgentChangesDelivered") === true));
  return (
    <CollapsibleSection
      sectionId="activity"
      title="Activity"
      hint={data ? `(${data.length})` : undefined}
      defaultOpen={sectionDefaults("activity", { count: data?.length })}
    >
      {isPending ? (
        <p role="status" className="text-body-md text-text-muted">
          Loading activity…
        </p>
      ) : error ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load activity.</span>
          <Button variant="secondary" onClick={() => void refetch()}>
            Retry
          </Button>
        </div>
      ) : data.length === 0 ? (
        <p className="text-body-md text-text-muted">No activity yet</p>
      ) : (
        <ol className="flex flex-col gap-3 border-l border-border-default pl-4">
          {data.map((entry) => (
            <Entry key={entry.id} entry={entry} host={host} />
          ))}
        </ol>
      )}
    </CollapsibleSection>
  );
}
