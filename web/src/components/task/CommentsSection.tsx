"use client";

import { useEffect, useRef, useState, type KeyboardEvent, type ReactNode } from "react";
import { CollapsibleSection } from "@/components/common/CollapsibleSection";
import { FormMessage } from "@/components/common/FormMessage";
import { Button, Comment } from "@/components/ui";
import { useRefinementRounds } from "@/lib/api/agents";
import { answerBoxId } from "@/lib/api/analyst";
import type { WriteError } from "@/lib/api/problem";
import { useAddComment, useEditComment } from "@/lib/api/taskMutations";
import { useTaskComments } from "@/lib/api/tasks";
import type { Comment as CommentDto, TaskWithEtag } from "@/lib/api/types";
import { openSection, revealElement, sectionDefaults } from "@/lib/sections";
import { initialsOf, useAuth } from "@/lib/auth/AuthProvider";
import { Textarea } from "./Textarea";
import { useWriteFeedback } from "./useWriteFeedback";

const DATE_TIME = new Intl.DateTimeFormat("en-GB", {
  day: "numeric",
  month: "short",
  year: "numeric",
  hour: "2-digit",
  minute: "2-digit",
  timeZone: "UTC",
});

const kindOf = (kind: CommentDto["author"]["kind"]) => (kind === "Agent" ? "agent" : "human");

interface ComposerProps {
  label: string;
  submitLabel: string;
  placeholder?: string;
  initial?: string;
  autoFocus?: boolean;
  /** Edit mode: Submit stays disabled until the text differs from `initial`. */
  requireChange?: boolean;
  /** Resolves to the described error, or null on success; on an error the typed text stays. */
  run: (body: string) => Promise<WriteError | null>;
  onDone?: () => void;
  onCancel?: () => void;
}

/** Textarea + Submit (+ Cancel). Empty or whitespace-only text disables Submit; Escape cancels when a Cancel handler exists. */
function Composer({ label, submitLabel, placeholder, initial = "", autoFocus, requireChange, run, onDone, onCancel }: ComposerProps) {
  const [body, setBody] = useState(initial);
  const [error, setError] = useState<WriteError | null>(null);
  const [busy, setBusy] = useState(false);
  const trimmed = body.trim();
  const disabled = busy || trimmed === "" || (requireChange === true && body === initial);

  async function submit() {
    if (disabled) return;
    setBusy(true);
    setError(null);
    const failure = await run(trimmed);
    setBusy(false);
    if (failure) {
      setError(failure);
      return;
    }
    setBody("");
    onDone?.();
  }

  const onKeyDown = (e: KeyboardEvent) => {
    if (e.key === "Escape" && onCancel) {
      e.preventDefault();
      onCancel();
    }
  };

  return (
    <form
      className="flex flex-col gap-2"
      onSubmit={(e) => {
        e.preventDefault();
        void submit();
      }}
      onKeyDown={onKeyDown}
    >
      <Textarea
        label={label}
        rows={3}
        placeholder={placeholder}
        value={body}
        autoFocus={autoFocus}
        maxLength={10000}
        onChange={(e) => setBody(e.target.value)}
        error={error?.fieldErrors.body}
      />
      <FormMessage message={error && !error.fieldErrors.body ? error.message : undefined} />
      <div className="flex justify-end gap-2">
        {onCancel ? (
          <Button variant="secondary" onClick={onCancel}>
            Cancel
          </Button>
        ) : null}
        <Button type="submit" disabled={disabled}>
          {busy ? "Working…" : submitLabel}
        </Button>
      </div>
    </form>
  );
}

/**
 * Comments (F7): list with one level of replies, the composer, Reply on top-level comments (except the analyst's refinement
 * questions, which link to their answer box: "Answer in refinement") and Edit on the signed-in user's own
 * human comments (ADR 0039; never on agent comments or other members' comments). Agent comments use the Comment agent variant
 * (violet, sparkle avatar, "AI" badge; task 3.6 R11).
 */
export function CommentsSection({ task }: { task: TaskWithEtag }) {
  const { data, isPending, error, refetch } = useTaskComments(task.id);
  const { user } = useAuth();
  const add = useAddComment(task.projectId);
  const edit = useEditComment(task.projectId);
  const fail = useWriteFeedback();
  const rounds = useRefinementRounds(task.id);
  // Figma 2:257: refinement comments carry "Refinement round n · question i/m" (the agent's question) or "· answer i/m" tags.
  const refinementTags = new Map<string, string>();
  // 3.6 review 1 R1-13: an agent question comment never offers Reply (a reply would not answer the question); while the question
  // is open and answerable, it links to its answer box in the refinement section instead. Value: the question id, or null.
  const questionComments = new Map<string, string | null>();
  for (const round of rounds.data?.items ?? []) {
    const total = round.questions.length;
    round.questions.forEach((q, i) => {
      questionComments.set(
        q.questionCommentId,
        round.outcome === "Open" && !q.answerCommentId && task.status === "Backlog" ? q.id : null,
      );
      refinementTags.set(q.questionCommentId, `Refinement round ${round.roundNumber} · question ${i + 1}/${total}`);
      if (q.answerCommentId) refinementTags.set(q.answerCommentId, `Refinement round ${round.roundNumber} · answer ${i + 1}/${total}`);
    });
  }
  const [replyingTo, setReplyingTo] = useState<string | null>(null);
  const [editing, setEditing] = useState<string | null>(null);
  const [focusId, setFocusId] = useState<string | null>(null);
  const focusAfter = useRef<string | null>(null);

  // Returns focus to the Reply / Edit button that opened an inline composer once it is gone.
  useEffect(() => {
    if (replyingTo === null && editing === null && focusAfter.current) {
      document.getElementById(focusAfter.current)?.focus();
      focusAfter.current = null;
    }
  }, [replyingTo, editing, focusId]);

  // F1: a deep link to a comment (#comment-<id>) expands the section; the scroll waits for the comments to load.
  const loaded = data !== undefined;
  useEffect(() => {
    const reveal = () => {
      const id = window.location.hash.slice(1);
      if (id.startsWith("comment-")) revealElement("comments", id);
    };
    if (window.location.hash.startsWith("#comment-")) openSection("comments");
    if (loaded) reveal();
    window.addEventListener("hashchange", reveal);
    return () => window.removeEventListener("hashchange", reveal);
  }, [loaded]);

  const closeInline = (buttonId: string) => {
    focusAfter.current = buttonId;
    setReplyingTo(null);
    setEditing(null);
    setFocusId(buttonId);
  };

  const addRun = (replyTo?: string) => async (body: string) => {
    try {
      await add.mutateAsync({ taskId: task.id, body, replyTo });
      return null;
    } catch (err) {
      return fail(err);
    }
  };

  const editRun = (commentId: string) => async (body: string) => {
    try {
      await edit.mutateAsync({ taskId: task.id, commentId, body, etag: task.etag });
      return null;
    } catch (err) {
      return fail(err);
    }
  };

  const comments = data ?? [];
  const byId = new Map(comments.map((c) => [c.id, c]));
  // One level only: a reply to a reply hangs under the top-level comment it descends from.
  const rootOf = (c: CommentDto): string => {
    let cur = c;
    const seen = new Set<string>();
    while (cur.replyTo && byId.has(cur.replyTo) && !seen.has(cur.id)) {
      seen.add(cur.id);
      cur = byId.get(cur.replyTo)!;
    }
    return cur.id;
  };
  const roots = comments.filter((c) => rootOf(c) === c.id);
  const repliesOf = (id: string) => comments.filter((c) => rootOf(c) !== c.id && rootOf(c) === id);

  function renderComment(c: CommentDto, isReply: boolean): ReactNode {
    const own = c.author.kind === "Human" && user !== null && c.author.userId === user.id;
    const replyId = `comment-reply-${c.id}`;
    const editId = `comment-edit-${c.id}`;
    const isEditing = editing === c.id;
    // 3.6 review 2 R2-04: until the rounds are known, an agent comment may be a question: offer no Reply on it yet.
    const isQuestion = questionComments.has(c.id) || (rounds.isPending && c.author.kind === "Agent");
    const openQuestionId = questionComments.get(c.id) ?? null;
    return (
      <Comment
        author={c.authorDisplayName}
        authorKind={kindOf(c.author.kind)}
        initials={c.author.kind === "Human" ? initialsOf(c.authorDisplayName) : undefined}
        meta={`${DATE_TIME.format(new Date(c.createdAt))}${c.editedAt ? " · edited" : ""}`}
        tag={refinementTags.get(c.id)}
        actions={
          isEditing ? undefined : (
            <>
              {openQuestionId ? (
                <Button
                  variant="ghost"
                  className="h-7 px-2"
                  onClick={() => {
                    revealElement("refinement", answerBoxId(openQuestionId));
                  }}
                >
                  Answer in refinement
                </Button>
              ) : null}
              {isReply || isQuestion ? null : (
                <Button
                  id={replyId}
                  variant="ghost"
                  className="h-7 px-2"
                  onClick={() => {
                    setEditing(null);
                    setReplyingTo(c.id);
                  }}
                >
                  Reply
                </Button>
              )}
              {own ? (
                <Button
                  id={editId}
                  variant="ghost"
                  className="h-7 px-2"
                  onClick={() => {
                    setReplyingTo(null);
                    setEditing(c.id);
                  }}
                >
                  Edit
                </Button>
              ) : null}
            </>
          )
        }
      >
        {isEditing ? (
          <Composer
            label="Edit comment"
            submitLabel="Save"
            initial={c.body}
            autoFocus
            requireChange
            run={editRun(c.id)}
            onDone={() => closeInline(editId)}
            onCancel={() => closeInline(editId)}
          />
        ) : (
          <p className="whitespace-pre-wrap">{c.body}</p>
        )}
      </Comment>
    );
  }

  return (
    <CollapsibleSection
      sectionId="comments"
      title="Comments"
      hint={data ? `(${data.length})` : undefined}
      defaultOpen={sectionDefaults("comments", { count: data?.length })}
    >
      {isPending ? (
        <p role="status" className="text-body-md text-text-muted">
          Loading comments…
        </p>
      ) : error ? (
        <div role="alert" className="flex items-center gap-3 text-body-md text-text-danger">
          <span>Could not load comments.</span>
          <Button variant="secondary" onClick={() => void refetch()}>
            Retry
          </Button>
        </div>
      ) : roots.length === 0 ? (
        <p className="text-body-md text-text-muted">No comments yet</p>
      ) : (
        <ul className="flex flex-col gap-4">
          {roots.map((c) => (
            <li key={c.id} id={`comment-${c.id}`} className="flex scroll-mt-4 flex-col gap-3">
              {renderComment(c, false)}
              {repliesOf(c.id).length > 0 ? (
                <ul aria-label={`Replies to ${c.authorDisplayName}`} className="ml-10 flex flex-col gap-3">
                  {repliesOf(c.id).map((r) => (
                    <li key={r.id} id={`comment-${r.id}`} className="scroll-mt-4">
                      {renderComment(r, true)}
                    </li>
                  ))}
                </ul>
              ) : null}
              {replyingTo === c.id ? (
                <div className="ml-10">
                  <Composer
                    label={`Reply to ${c.authorDisplayName}`}
                    submitLabel="Send reply"
                    autoFocus
                    run={addRun(c.id)}
                    onDone={() => closeInline(`comment-reply-${c.id}`)}
                    onCancel={() => closeInline(`comment-reply-${c.id}`)}
                  />
                </div>
              ) : null}
            </li>
          ))}
        </ul>
      )}
      <Composer
        label="Write a comment"
        placeholder="Write a comment or answer the analyst…"
        submitLabel="Comment"
        run={addRun()}
      />
    </CollapsibleSection>
  );
}
