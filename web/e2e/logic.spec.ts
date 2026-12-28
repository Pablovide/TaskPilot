import { expect, test } from "@playwright/test";
import type { AgentRunDelivery, Board, TaskCard, TaskStatus } from "../src/lib/api/types";
import { moveCardInBoard, replaceCardVersion } from "../src/lib/board/cache";
import { MIN_GAP, fullIndexFromVisible, positionAt } from "../src/lib/board/position";
import { GENERIC_SENTENCE, describeActivity, describeActivityChip, formatAbsoluteTime, formatEstimatedCost, formatBytes, formatDateUtc, formatRelativeTime, parseActivityData } from "../src/lib/activity";
import { COLUMN_ORDER, REASON_BLOCKED, REASON_DONE, REASON_NOT_ALLOWED, allowedTargets, canDrop, isForward } from "../src/lib/board/transitions";
import { analystRetryDisabledReason, isRetryableRun, retryDisabledReason } from "../src/lib/api/retry";
import { isCountSection, sectionDefaults, sectionStorageKey, type SectionId } from "../src/lib/sections";
import { toConfigureRequest, type AiProviderFormValues } from "../src/lib/api/aiProvider";
import {
  AGENT_PUSH_CI_WARNING, DEFAULT_BRANCH_REFUSED, DELIVERY_FAILURE_TEXT, DELIVERY_POLL_MS, DELIVERY_STALE_MS, GENERIC_FAILURE_TEXT, agentPushRequest,
  agentPushSwitch, canRetryDelivery, defaultBranchError, deliveryFailureText, deliveryPollInterval, deliveryRetryDisabledReason, describeDelivery,
  describeSyncState, earlierDeliveryRun, handoverDeliveryText, hasPushedCommit, mayHavePushedCommit, newRunBlocker, notSyncedText, proposalNote, pullRequestChip, pullRequestHref, pullRequestLabel,
  pushPermissionHelp, repositoryHost,
} from "../src/lib/api/delivery";
import { ESCALATION_TEXT, STATIC_VALIDATION_LABEL, describePipelineStages, gitApplyCommand, handoverBlockers, missingContextQuestion, patchFileName, parseUnifiedDiff, reviewLabel, splitTestSummary, stageChipLabel, testLabel } from "../src/lib/api/pipeline";

// DECISION: the pure board modules (C6) are imported straight from src/ and run under the Playwright runner without a page
// (F13). Playwright transpiles the TypeScript itself, so the Next tsconfig is not an obstacle (these modules import only
// types). Rejected: covering them through UI E2E only, which would leave the gap and exhausted-gap cases untestable.

// The expectation is written independently of transitions.ts: it is the `switch` of TaskTransitions.ForDrag
// (src/TaskPilot.Domain.Contracts/Tasks/TaskItems/TaskTransitions.cs), pair by pair.
const FOR_DRAG_VALID = new Set([
  "Backlog>ToDo",
  "ToDo>Doing",
  "Doing>Review",
  "Review>Doing",
  "Review>Done",
  "ToDo>Backlog",
  "Doing>Backlog",
  "Review>Backlog",
  // C2 (post-3.8): back to ToDo from Doing and Review, and both reopen moves out of Done.
  "Doing>ToDo",
  "Review>ToDo",
  "Done>Backlog",
  "Done>ToDo",
]);

const human = { kind: "Human" as const, userId: "u1" };
const blockedInfo = { text: "waiting", at: "2026-01-01T00:00:00Z" };

function card(status: TaskStatus, extra: Partial<TaskCard> = {}): TaskCard {
  return {
    id: "t",
    key: "TP-1",
    number: 1,
    title: "t",
    status,
    position: 1,
    reporter: human,
    assignee: human,
    score: null,
    blocked: null,
    updatedAt: "2026-01-01T00:00:00Z",
    version: 1,
    commentCount: 0,
    attachmentCount: 0,
    linkCount: 0,
    blockedByOpen: 0,
    ...extra,
  };
}

test.describe("transitions.canDrop mirrors TaskTransitions.ForDrag", () => {
  for (const from of COLUMN_ORDER) {
    for (const to of COLUMN_ORDER) {
      test(`${from} -> ${to}`, () => {
        const result = canDrop(card(from), to);
        if (from === to) {
          expect(result).toEqual(from === "Done" ? { ok: false, reason: REASON_DONE } : { ok: true });
        } else if (FOR_DRAG_VALID.has(`${from}>${to}`)) {
          expect(result.ok).toBe(true);
        } else {
          expect(result).toEqual({ ok: false, reason: REASON_NOT_ALLOWED });
        }
      });
    }
  }

  test("transitions mirror C2 table", () => {
    const valid: string[] = [];
    for (const from of COLUMN_ORDER) {
      for (const to of COLUMN_ORDER) {
        if (from === to) continue;
        const ok = canDrop(card(from), to).ok;
        expect(ok, `${from}>${to}`).toBe(FOR_DRAG_VALID.has(`${from}>${to}`));
        expect(allowedTargets(from).includes(to), `allowedTargets ${from}>${to}`).toBe(ok);
        if (ok) valid.push(`${from}>${to}`);
      }
    }
    expect(valid).toHaveLength(12);
  });

  test("Done drags to ToDo and Backlog only", () => {
    expect([...allowedTargets("Done")].sort()).toEqual(["Backlog", "ToDo"]);
    expect(canDrop(card("Done"), "ToDo")).toEqual({ ok: true });
    expect(canDrop(card("Done"), "Backlog")).toEqual({ ok: true });
    for (const to of ["Doing", "Review"] as const) expect(canDrop(card("Done"), to)).toEqual({ ok: false, reason: REASON_NOT_ALLOWED });
    expect(canDrop(card("Done"), "Done")).toEqual({ ok: false, reason: REASON_DONE });
    // A block does not stop a backward move.
    expect(canDrop(card("Done", { blocked: blockedInfo }), "ToDo")).toEqual({ ok: true });
  });

  test("requirements: Backlog->ToDo needs a score, ToDo->Doing needs an assignee only when there is none", () => {
    expect(canDrop(card("Backlog"), "ToDo")).toEqual({ ok: true, requires: "score" });
    expect(canDrop(card("ToDo", { assignee: null }), "Doing")).toEqual({ ok: true, requires: "assignee" });
    expect(canDrop(card("ToDo", { assignee: human }), "Doing")).toEqual({ ok: true });
    expect(canDrop(card("ToDo", { assignee: { kind: "Agent", userId: null } }), "Doing")).toEqual({ ok: true });
    expect(canDrop(card("Doing", { assignee: null }), "Review")).toEqual({ ok: true });
  });

  test("blocked rule: forward moves are refused with 'Blocked', backward moves and reorder stay allowed (ADR 0017)", () => {
    const blocked = { blocked: blockedInfo };
    expect(canDrop(card("Backlog", blocked), "ToDo")).toEqual({ ok: false, reason: REASON_BLOCKED });
    expect(canDrop(card("ToDo", blocked), "Doing")).toEqual({ ok: false, reason: REASON_BLOCKED });
    expect(canDrop(card("Doing", blocked), "Review")).toEqual({ ok: false, reason: REASON_BLOCKED });
    expect(canDrop(card("Review", blocked), "Done")).toEqual({ ok: false, reason: REASON_BLOCKED });
    // backwards
    expect(canDrop(card("Review", blocked), "Doing")).toEqual({ ok: true });
    for (const from of ["ToDo", "Doing", "Review"] as const) expect(canDrop(card(from, blocked), "Backlog")).toEqual({ ok: true });
    for (const from of ["Doing", "Review"] as const) expect(canDrop(card(from, blocked), "ToDo")).toEqual({ ok: true });
    // same column
    expect(canDrop(card("Doing", blocked), "Doing")).toEqual({ ok: true });
    // an invalid pair is "not allowed", not "blocked"
    expect(canDrop(card("Backlog", blocked), "Done")).toEqual({ ok: false, reason: REASON_NOT_ALLOWED });
  });

  test("isForward follows the column order", () => {
    expect(isForward("Backlog", "ToDo")).toBe(true);
    expect(isForward("Review", "Doing")).toBe(false);
    expect(isForward("Doing", "Doing")).toBe(false);
  });
});

test.describe("position.positionAt", () => {
  test("empty column -> 1", () => {
    expect(positionAt([], 0)).toBe(1);
    expect(positionAt([], 5)).toBe(1);
  });

  test("bottom -> last + 1", () => {
    expect(positionAt([1, 2, 3], 3)).toBe(4);
    expect(positionAt([0.25], 1)).toBe(1.25);
  });

  test("between two cards -> midpoint", () => {
    expect(positionAt([1, 2, 3], 1)).toBe(1.5);
    expect(positionAt([1, 2, 3], 2)).toBe(2.5);
    expect(positionAt([0.5, 1], 1)).toBe(0.75);
  });

  test("top -> first / 2 while first is positive, first - 1 otherwise", () => {
    expect(positionAt([1, 2], 0)).toBe(0.5);
    expect(positionAt([0.5, 2], 0)).toBe(0.25);
    expect(positionAt([0, 1], 0)).toBe(-1);
    expect(positionAt([-2, 1], 0)).toBe(-3);
  });

  test("index is clamped and a non-finite index appends", () => {
    expect(positionAt([1, 2], -4)).toBe(0.5);
    expect(positionAt([1, 2], 99)).toBe(3);
    expect(positionAt([1, 2], Number.NaN)).toBe(3);
    expect(positionAt([1, 2, 3], 1.9)).toBe(1.5);
  });

  test("exhausted gap -> null (between and top), the bottom is never exhausted", () => {
    expect(positionAt([1, 1 + MIN_GAP / 2], 1)).toBeNull();
    expect(positionAt([1, 1], 1)).toBeNull();
    expect(positionAt([1, 1 + 1e-6], 1)).not.toBeNull();
    expect(positionAt([MIN_GAP / 4], 0)).toBeNull();
    expect(positionAt([1, 2], 2)).toBe(3);
  });

  test("a result that is not finite -> null", () => {
    expect(positionAt([Number.POSITIVE_INFINITY], 1)).toBeNull();
  });

  test("fullIndexFromVisible maps a filtered drop index to the full column", () => {
    const full = ["a", "b", "c", "d"];
    expect(fullIndexFromVisible(full, ["b", "d"], 0)).toBe(1); // before b
    expect(fullIndexFromVisible(full, ["b", "d"], 1)).toBe(3); // before d
    expect(fullIndexFromVisible(full, ["b", "d"], 2)).toBe(4); // after the last visible -> end
    expect(fullIndexFromVisible(full, [], 0)).toBe(4);
    expect(fullIndexFromVisible(full, ["zzz"], 0)).toBe(4); // unknown id -> end
  });
});

test.describe("cache helpers", () => {
  const board = (): Board => ({
    projectId: "p",
    columns: [
      { status: "Backlog", tasks: [card("Backlog", { id: "a", position: 1 }), card("Backlog", { id: "b", position: 2 }), card("Backlog", { id: "c", position: 3 })] },
      { status: "ToDo", tasks: [card("ToDo", { id: "d", position: 1 })] },
      { status: "Doing", tasks: [] },
      { status: "Review", tasks: [] },
      { status: "Done", tasks: [] },
    ],
  });
  const ids = (b: Board, s: TaskStatus) => b.columns.find((c) => c.status === s)!.tasks.map((t) => t.id);

  test("moves a card to another column at an index and updates status and position", () => {
    const before = board();
    const after = moveCardInBoard(before, "b", "ToDo", 0, 0.5);
    expect(ids(after, "Backlog")).toEqual(["a", "c"]);
    expect(ids(after, "ToDo")).toEqual(["b", "d"]);
    const moved = after.columns[1].tasks[0];
    expect(moved.status).toBe("ToDo");
    expect(moved.position).toBe(0.5);
  });

  test("moveCardInBoard clears the assignee into Backlog and ToDo only", () => {
    const assigned = { assignee: { kind: "Human" as const, userId: "u1" }, assigneeDisplayName: "Ada Lovelace" };
    const statuses: TaskStatus[] = ["Backlog", "ToDo", "Doing", "Review", "Done"];
    for (const from of statuses) {
      for (const to of statuses) {
        const before: Board = { projectId: "p", columns: statuses.map((status) => ({ status, tasks: status === from ? [card(from, { id: "x", ...assigned })] : [] })) };
        const moved = moveCardInBoard(before, "x", to, 0, 5).columns.find((c) => c.status === to)!.tasks[0];
        // A reorder inside Backlog or ToDo is no transition and keeps the assignee.
        const cleared = from !== to && (to === "Backlog" || to === "ToDo");
        expect({ assignee: moved.assignee, name: moved.assigneeDisplayName }, `${from} -> ${to}`).toEqual(
          cleared ? { assignee: null, name: null } : { assignee: assigned.assignee, name: assigned.assigneeDisplayName },
        );
      }
    }
  });

  test("does not mutate its input", () => {
    const before = board();
    const snapshot = JSON.stringify(before);
    moveCardInBoard(before, "a", "Doing", 0, 1);
    replaceCardVersion(before, "a", 9);
    expect(JSON.stringify(before)).toBe(snapshot);
  });

  test("reorders inside a column, the index counted without the card itself", () => {
    const after = moveCardInBoard(board(), "a", "Backlog", 2, 3.5);
    expect(ids(after, "Backlog")).toEqual(["b", "c", "a"]);
    expect(after.columns[0].tasks[2].position).toBe(3.5);
  });

  test("null position keeps the current position; index is clamped; empty column", () => {
    const after = moveCardInBoard(board(), "c", "Doing", 99, null);
    expect(ids(after, "Doing")).toEqual(["c"]);
    expect(after.columns[2].tasks[0].position).toBe(3);
    expect(ids(moveCardInBoard(board(), "c", "ToDo", -5, 1), "ToDo")).toEqual(["c", "d"]);
  });

  test("unknown task or column returns the same board", () => {
    const before = board();
    expect(moveCardInBoard(before, "nope", "ToDo", 0, 1)).toBe(before);
    expect(moveCardInBoard(before, "a", "Nowhere" as TaskStatus, 0, 1)).toBe(before);
  });

  test("columns not touched keep their identity", () => {
    const before = board();
    const after = moveCardInBoard(before, "a", "Doing", 0, 1);
    expect(after.columns[1]).toBe(before.columns[1]);
    expect(after.columns[3]).toBe(before.columns[3]);
  });

  test("replaceCardVersion sets the version of one card only", () => {
    const before = board();
    const after = replaceCardVersion(before, "b", 42);
    expect(after.columns[0].tasks.map((t) => t.version)).toEqual([1, 42, 1]);
    expect(after.columns[1]).toBe(before.columns[1]);
    expect(replaceCardVersion(before, "nope", 3)).toBe(before);
  });
});

// ---- Activity sentences and size formatting (task 3.4, A7/A10, ADR 0093) ----
// The expectations are the "Activity sentence table" of the WS3 report and docs/domain/activity.md, written here independently of activity.ts.
const ada = { kind: "Human", id: "u1", name: "Ada Lovelace" };
const entry = (type: string, data: unknown) => ({ type, data: typeof data === "string" ? data : JSON.stringify(data) });
const sentence = (type: string, data: unknown) => describeActivity(entry(type, data)).sentence;

test.describe("activity.describeActivity: one sentence per ActivityType", () => {
  const cases: [string, string, unknown, string][] = [
    ["TaskCreated", "task created", { v: 1, key: "TP-12" }, "created TP-12"],
    ["StatusChanged", "move", { v: 1, from: "ToDo", to: "Doing" }, "moved from ToDo to Doing"],
    ["StatusChanged", "promote with score", { v: 1, from: "Backlog", to: "ToDo", score: 5 }, "set score 5 and moved to ToDo"],
    ["Assigned", "first assignment", { v: 1, assignee: ada }, "assigned this to Ada Lovelace"],
    ["Reassigned", "human to agent", { v: 1, from: ada, to: { kind: "Agent" } }, "reassigned from Ada Lovelace to AI Agent"],
    ["Blocked", "blocked", { v: 1 }, "flagged this as blocked"],
    ["Unblocked", "unblocked", { v: 1 }, "cleared the block"],
    ["CommentAdded", "comment", { v: 1, commentId: "c1" }, "commented"],
    ["CommentEdited", "edited comment", { v: 1, commentId: "c2" }, "edited a comment"],
    ["DetailsEdited", "title", { v: 1, fields: ["title"] }, "edited the title"],
    ["DetailsEdited", "description", { v: 1, fields: ["description"] }, "edited the description"],
    ["DetailsEdited", "both", { v: 1, fields: ["title", "description"] }, "edited the title and the description"],
    ["AttachmentAdded", "upload", { v: 1, attachmentId: "a1", fileName: "design.pdf", sizeBytes: 245760 }, "uploaded design.pdf (240 KB)"],
    ["LinkAdded", "with key", { v: 1, linkId: "l1", targetTaskId: "t3", targetKey: "TP-3", linkType: "Blocks" }, "linked TP-3 (blocks)"],
    ["LinkAdded", "without key", { v: 1, linkId: "l1", targetTaskId: "t3", linkType: "DependsOn" }, "linked another task (depends on)"],
    ["LinkAdded", "relates to", { v: 1, linkId: "l1", targetTaskId: "t3", targetKey: "TP-9", linkType: "RelatesTo" }, "linked TP-9 (relates to)"],
    ["LinkRemoved", "with key", { v: 1, linkId: "l1", targetTaskId: "t3", targetKey: "TP-3", linkType: "Blocks" }, "removed the link to TP-3 (blocks)"],
    ["RefinementEvaluated", "reserved type", { v: 1 }, "evaluated the refinement"],
    ["AgentRunStarted", "reserved type", { v: 1 }, "started an agent run"],
    ["AgentRunQueued", "pipeline queued", { v: 1, kind: "Pipeline" }, "queued the pipeline"],
    ["AgentRunFinished", "reserved type", { v: 1 }, "finished an agent run"],
    ["AgentStageCompleted", "review bounce", { v: 1, stage: "Reviewer", cycle: 2, outcome: "Bounce" }, "completed the reviewer stage, cycle 2 (bounced the change back)"],
    ["AgentStageCompleted", "architect pass", { v: 1, stage: "Architect", cycle: 1, outcome: "Pass", findings: [] }, "completed the architect stage (passed)"],
    ["AgentStageCompleted", "architect again", { v: 1, stage: "Architect", cycle: 2, outcome: "Pass", findings: [] }, "completed the architect stage, cycle 2 (passed)"],
    ["AgentStageCompleted", "tester pass", { v: 1, stage: "Tester", cycle: 2, outcome: "Pass", findings: [] }, "completed the tester stage, cycle 2 (passed)"],
    ["AgentStageCompleted", "tester bounce", { v: 1, stage: "Tester", cycle: 1, outcome: "Bounce", findings: [] }, "completed the tester stage (bounced the change back)"],
    ["AgentStageCompleted", "tester blocked", { v: 1, stage: "Tester", cycle: 1, outcome: "Blocked", findings: [] }, "completed the tester stage (was blocked)"],
    ["AgentHandover", "agent handover", { v: 1, branch: "tp-1", instruction: "Add retry", to: { kind: "Agent" } }, `handed this to AI Agent on branch tp-1: ${String.fromCharCode(0x201c)}Add retry${String.fromCharCode(0x201d)}`],
    ["AttachmentRemoved", "removed upload", { v: 1, attachmentId: "a1", fileName: "design.pdf" }, "removed the attachment design.pdf"],
    ["AgentRunRetried", "pipeline retry", { v: 1, runId: "r2", kind: "Pipeline", previousRunId: "r1" }, "retried the pipeline"],
    ["AgentRunRetried", "analyst retry", { v: 1, runId: "r2", kind: "Analyst" }, "retried the analyst"],
    ["Unassigned", "moved to ToDo", { v: 1, from: ada, reason: "MovedToToDo" }, "unassigned Ada Lovelace (moved to ToDo)"],
    ["Unassigned", "agent, moved to Backlog", { v: 1, from: { kind: "Agent" }, reason: "MovedToBacklog" }, "unassigned AI Agent (moved to Backlog)"],
    ["Unassigned", "unknown reason", { v: 1, from: ada, reason: "Other" }, "unassigned Ada Lovelace"],
    ["RepositorySyncRequested", "new sync", { v: 1, coalesced: false }, "requested a repository sync"],
    ["RepositorySyncRequested", "coalesced", { v: 1, coalesced: true }, "requested a repository sync (one was already pending)"],
    ["SummaryAdded", "agent summary", { v: 1, authorKind: "Agent", runId: "r1", outcome: "Completed" }, "added a run summary (completed)"],
  ];
  for (const [type, label, data, expected] of cases) {
    test(`${type} (${label}) -> "${expected}"`, () => {
      const view = describeActivity(entry(type, data));
      expect(view.sentence).toBe(expected);
      expect(view.known).toBe(true);
    });
  }

  test("all 23 ActivityTypes have a case", () => {
    const all = [
      "TaskCreated", "StatusChanged", "Assigned", "Reassigned", "Blocked", "Unblocked", "CommentAdded", "AgentRunQueued",
      "RefinementEvaluated", "AgentRunStarted", "AgentRunFinished",
      "DetailsEdited", "CommentEdited", "AttachmentAdded", "LinkAdded", "LinkRemoved",
      "AgentStageCompleted", "AgentHandover", "SummaryAdded", "AttachmentRemoved", "AgentRunRetried", "Unassigned", "RepositorySyncRequested",
    ];
    expect(all).toHaveLength(23);
    const covered = new Set(cases.map(([type]) => type));
    for (const type of all) expect(covered, type).toContain(type);
  });

  test("comment entries expose the comment id for the #comment-<id> link", () => {
    expect(describeActivity(entry("CommentAdded", { v: 1, commentId: "c1" })).commentId).toBe("c1");
    expect(describeActivity(entry("CommentEdited", { v: 1, commentId: "c2" })).commentId).toBe("c2");
    expect(describeActivity(entry("CommentAdded", { v: 1 })).commentId).toBeUndefined();
  });

  test("run-finished copy explains choreography follow-up errors", () => {
    expect(sentence("AgentRunFinished", { v: 1, kind: "Pipeline", status: "Escalated", followUp: "not-applied:Tasks.Blocked" }))
      .toBe("reported the pipeline run escalated; not applied: the task is blocked");
    expect(sentence("AgentRunFinished", { v: 1, kind: "Pipeline", status: "Succeeded", followUp: "not-applied:Future.Code" }))
      .toBe("reported the pipeline run succeeded; not applied: Future.Code");
    expect(sentence("SummaryAdded", { v: 1, authorKind: "Human", outcome: "Partial" })).toBe("added a note to the task memory (partial)");
  });

  test("a finished Full run reads with its review and test loops", () => {
    const finished = (extra: object) => sentence("AgentRunFinished", { v: 1, kind: "Pipeline", profile: "Full", ...extra });
    expect(finished({ status: "Succeeded", durationMs: 65000, reviewCycles: 2, testCycles: 1 }))
      .toBe("reported the pipeline run succeeded after 1 min 05 s, 2 review loops, 1 test loop");
    expect(finished({ status: "Succeeded", reviewCycles: 0, testCycles: 2 })).toBe("reported the pipeline run succeeded, 2 test loops");
    // Entries without `testCycles` (the shape written today) keep the review loops only.
    expect(finished({ status: "Succeeded", reviewCycles: 1 })).toBe("reported the pipeline run succeeded, 1 review loop");
    expect(finished({ status: "Escalated", escalationKind: "TestLoopLimit", reviewCycles: 0, testCycles: 3, reason: "The tester bounced more than 3 times." }))
      .toBe("reported the pipeline run escalated (test loop limit), 3 test loops: The tester bounced more than 3 times.");
  });

  test("an unknown type renders the generic line and is marked unknown", () => {
    const view = describeActivity(entry("FutureType", { v: 1, anything: true }));
    expect(view).toEqual({ sentence: GENERIC_SENTENCE, known: false });
    expect(GENERIC_SENTENCE).toBe("recorded an activity");
  });

  test("bad `data` never throws: not JSON, JSON that is not an object, wrong version, missing fields", () => {
    expect(sentence("StatusChanged", "not json")).toBe(GENERIC_SENTENCE);
    expect(sentence("TaskCreated", "null")).toBe(GENERIC_SENTENCE);
    expect(sentence("TaskCreated", "[]")).toBe(GENERIC_SENTENCE);
    expect(sentence("TaskCreated", "42")).toBe(GENERIC_SENTENCE);
    expect(sentence("StatusChanged", { v: 2, from: "ToDo", to: "Doing" })).toBe(GENERIC_SENTENCE);
    expect(sentence("Blocked", { v: 2 })).toBe(GENERIC_SENTENCE);
    expect(sentence("StatusChanged", { v: 1, from: "ToDo", to: "Nowhere" })).toBe(GENERIC_SENTENCE);
    expect(sentence("Assigned", { v: 1 })).toBe(GENERIC_SENTENCE);
    expect(sentence("Reassigned", { v: 1, from: ada })).toBe(GENERIC_SENTENCE);
    expect(sentence("Unassigned", { v: 1, reason: "MovedToToDo" })).toBe(GENERIC_SENTENCE);
    // Types without fields keep their sentence for rows written before 3.4 (empty or non-JSON data).
    expect(sentence("Blocked", "")).toBe("flagged this as blocked");
    expect(sentence("Unblocked", "not json")).toBe("cleared the block");
    // Field-bearing types degrade to a shorter sentence, not a crash.
    expect(sentence("TaskCreated", { v: 1 })).toBe("created this task");
    expect(sentence("StatusChanged", { v: 1, to: "Done" })).toBe("moved to Done");
    expect(sentence("DetailsEdited", { v: 1, fields: [] })).toBe("edited the details");
    expect(sentence("AttachmentAdded", { v: 1 })).toBe("uploaded a file");
    expect(sentence("AttachmentAdded", { v: 1, fileName: "a.txt" })).toBe("uploaded a.txt");
    expect(sentence("LinkAdded", { v: 1, linkType: "Strange" })).toBe("linked another task (relates to)");
    expect(sentence("Assigned", { v: 1, assignee: { kind: "Human" } })).toBe("assigned this to a teammate");
    expect(() => describeActivity({ type: "StatusChanged", data: undefined as unknown as string })).not.toThrow();
  });

  test("unknown properties are ignored; data is text, never markup", () => {
    expect(sentence("StatusChanged", { v: 1, from: "ToDo", to: "Doing", extra: { a: 1 } })).toBe("moved from ToDo to Doing");
    expect(sentence("AttachmentAdded", { v: 1, fileName: "<b>x</b>.png", sizeBytes: 1 })).toBe("uploaded <b>x</b>.png (1 B)");
  });

  test("parseActivityData accepts v 1 or no v and rejects the rest", () => {
    expect(parseActivityData('{"v":1,"a":2}')).toEqual({ v: 1, a: 2 });
    expect(parseActivityData('{"a":2}')).toEqual({ a: 2 });
    expect(parseActivityData('{"v":2}')).toBeNull();
    expect(parseActivityData("nope")).toBeNull();
    expect(parseActivityData("[1]")).toBeNull();
  });
});

test.describe("agent pipeline pure helpers (P10, C20-C21, C26)", () => {
  test("stage chip labels cover queued, analyst, pipeline stages, unknown stage, and terminal runs", () => {
    expect(stageChipLabel({ kind: "Pipeline", status: "Queued", nextStage: "Planner", reviewCycles: 0 })).toBe("Queued");
    expect(stageChipLabel({ kind: "Analyst", status: "Running", nextStage: null, reviewCycles: 0 })).toBe("Analysing\u2026");
    expect(stageChipLabel({ kind: "Pipeline", status: "Running", nextStage: "Planner", reviewCycles: 0 })).toBe("Planning");
    expect(stageChipLabel({ kind: "Pipeline", status: "Running", nextStage: "Implementer", reviewCycles: 0 })).toBe("Implementing");
    expect(stageChipLabel({ kind: "Pipeline", status: "Running", nextStage: "Reviewer", reviewCycles: 1 })).toBe("Reviewing 2/3");
    expect(stageChipLabel({ kind: "Pipeline", status: "Running", nextStage: null, reviewCycles: 0 })).toBe("Running\u2026");
    expect(stageChipLabel({ kind: "Pipeline", status: "Succeeded", nextStage: null, reviewCycles: 0 })).toBeUndefined();
    expect(stageChipLabel(null)).toBeUndefined();
    expect(reviewLabel(99)).toBe("Review 3/3");
  });

  test("stage descriptions mark passes done, current stage running, bounce pending, and stopped stage blocked", () => {
    const stage = (name: "Planner" | "Reviewer", outcome: "Pass" | "Bounce") => ({
      stage: name, outcome, cycle: 1, findings: [], tokens: { input: 0, output: 0, total: 0 },
      at: "2026-01-01T00:00:00Z", promptTemplate: null, detail: null,
    });
    const view = (run: Partial<Parameters<typeof describePipelineStages>[0]>) => describePipelineStages({
      status: "Running", stages: [], nextStage: null, reviewCycles: 0, limits: { maxReviewCycles: 3, maxTestCycles: 0, maxStageExecutions: 20, maxAttempts: 3 }, ...run,
    } as Parameters<typeof describePipelineStages>[0]);
    expect(view({ status: "Running", nextStage: "Implementer", stages: [stage("Planner", "Pass"), stage("Reviewer", "Bounce")] }).map((s) => [s.status, s.detail]))
      .toEqual([["done", "done"], ["running", "running"], ["pending", "bounced"]]);
    expect(view({ status: "Escalated", nextStage: "Implementer", stages: [stage("Planner", "Pass")] }).map((s) => [s.status, s.detail]))
      .toEqual([["done", "done"], ["blocked", "stopped"], ["pending", "not run"]]);
  });

  test("patch filename uses the task key and first eight run-id hex characters", () => {
    expect(patchFileName("TP-12", "1A2B3C4D-EEEE-1111-2222-333344445555")).toBe("TP-12-run-1a2b3c4d.diff");
    expect(patchFileName("", "---")).toBe("task-run-run.diff");
    expect(gitApplyCommand("TP-12", "1A2B3C4D-EEEE")).toBe("git apply TP-12-run-1a2b3c4d.diff");
  });

  test("unified diff parser handles modify, create, delete, line numbers, notes, CRLF and removed header-like lines", () => {
    const files = parseUnifiedDiff([
      "diff --git a/a.txt b/a.txt", "index 111..222 100644", "--- a/a.txt", "+++ b/a.txt", "@@ -1,2 +1,2 @@",
      "--- this is a removed line", "+replacement", " context", "\\ No newline at end of file",
      "--- /dev/null", "+++ b/new.txt", "@@ -0,0 +1 @@", "+new",
      "--- a/gone.txt", "+++ /dev/null", "@@ -1 +0,0 @@", "-gone",
    ].join("\r\n"));
    expect(files.map(({ path, kind, added, removed }) => ({ path, kind, added, removed }))).toEqual([
      { path: "a.txt", kind: "Modify", added: 1, removed: 1 },
      { path: "new.txt", kind: "Create", added: 1, removed: 0 },
      { path: "gone.txt", kind: "Delete", added: 0, removed: 1 },
    ]);
    expect(files[0]?.hunks[0]?.lines).toEqual([
      { type: "remove", text: "-- this is a removed line", oldLine: 1 },
      { type: "add", text: "replacement", newLine: 1 },
      { type: "context", text: "context", oldLine: 2, newLine: 2 },
      { type: "note", text: "No newline at end of file" },
    ]);
    expect(parseUnifiedDiff("")).toEqual([]);
    expect(parseUnifiedDiff(null as unknown as string)).toEqual([]);
  });
});

test.describe("Full pipeline profile (9b, F7)", () => {
  type Run = Parameters<typeof describePipelineStages>[0];
  type Name = Run["stages"][number]["stage"];
  type Outcome = Run["stages"][number]["outcome"];
  /** "Planner", "Reviewer:Bounce": recorded stages in order. */
  const recorded = (...items: string[]) => items.map((item) => {
    const [stage, outcome = "Pass"] = item.split(":") as [Name, Outcome?];
    return { stage, outcome, cycle: 1, findings: [], tokens: { input: 0, output: 0, total: 0 }, at: "2026-12-27T10:00:00Z", promptTemplate: null, detail: null };
  });
  const chips = (run: Partial<Run>) => describePipelineStages({
    status: "Running", profile: "Full", stages: [], nextStage: null, reviewCycles: 0, testCycles: 0,
    limits: { maxReviewCycles: 3, maxTestCycles: 3, maxStageExecutions: 20, maxAttempts: 3 }, ...run,
  });
  const view = (run: Partial<Run>) => chips(run).map((c) => `${c.name}: ${c.status}, ${c.detail}`);
  const FIRST_PASS = ["Planner", "Architect", "Implementer", "Reviewer"];

  test("the chips come from the profile: five for Full, three for Minimal, null, missing and unknown", () => {
    const names = (profile: unknown) => chips({ profile: profile as Run["profile"] }).map((c) => c.name);
    expect(names("Full")).toEqual(["Planner", "Architect", "Implementer", "Reviewer", "Tester"]);
    for (const profile of ["Minimal", null, undefined, "Future"]) expect(names(profile), String(profile)).toEqual(["Planner", "Implementer", "Reviewer"]);
  });

  test("Full first run through: each stage runs in turn", () => {
    expect(view({ nextStage: "Planner" })).toEqual([
      "Planner: running, running", "Architect: pending, pending", "Implementer: pending, pending", "Reviewer: pending, pending", "Tester: pending, pending",
    ]);
    expect(view({ nextStage: "Architect", stages: recorded("Planner") }).slice(0, 3)).toEqual([
      "Planner: done, done", "Architect: running, running", "Implementer: pending, pending",
    ]);
    expect(view({ nextStage: "Tester", stages: recorded(...FIRST_PASS) })).toEqual([
      "Planner: done, done", "Architect: done, done", "Implementer: done, done", "Reviewer: done, passed · Review 1/3", "Tester: running, running · Test 1/3",
    ]);
  });

  test("Full design bounce: the reviewer reads bounced, the architect runs and the implementer is pending again", () => {
    const bounced = ["Planner", "Architect", "Implementer", "Reviewer:Bounce"];
    expect(view({ nextStage: "Architect", reviewCycles: 1, stages: recorded(...bounced) })).toEqual([
      "Planner: done, done", "Architect: running, running", "Implementer: pending, pending", "Reviewer: pending, bounced", "Tester: pending, pending",
    ]);
    expect(view({ nextStage: "Implementer", reviewCycles: 1, stages: recorded(...bounced, "Architect") })).toEqual([
      "Planner: done, done", "Architect: done, done", "Implementer: running, running", "Reviewer: pending, bounced", "Tester: pending, pending",
    ]);
  });

  test("Full other bounce: the architect stays done and the implementer runs", () => {
    expect(view({ nextStage: "Implementer", reviewCycles: 1, stages: recorded("Planner", "Architect", "Implementer", "Reviewer:Bounce") })).toEqual([
      "Planner: done, done", "Architect: done, done", "Implementer: running, running", "Reviewer: pending, bounced", "Tester: pending, pending",
    ]);
  });

  test("Full tester bounce: the tester reads bounced and the reviewer is pending, not done", () => {
    expect(view({ nextStage: "Implementer", testCycles: 1, stages: recorded(...FIRST_PASS, "Tester:Bounce") })).toEqual([
      "Planner: done, done", "Architect: done, done", "Implementer: running, running", "Reviewer: pending, pending", "Tester: pending, bounced",
    ]);
  });

  test("Full tester bounce then review running, then test running", () => {
    const again = [...FIRST_PASS, "Tester:Bounce", "Implementer"];
    expect(view({ nextStage: "Reviewer", testCycles: 1, stages: recorded(...again) })).toEqual([
      "Planner: done, done", "Architect: done, done", "Implementer: done, done", "Reviewer: running, running · Review 1/3", "Tester: pending, bounced",
    ]);
    expect(view({ nextStage: "Tester", testCycles: 1, stages: recorded(...again, "Reviewer") }).slice(3)).toEqual([
      "Reviewer: done, passed · Review 1/3", "Tester: running, running · Test 2/3",
    ]);
  });

  test("Full TestLoopLimit: only the tester is blocked", () => {
    const loop = ["Implementer", "Reviewer", "Tester:Bounce"];
    expect(view({ status: "Escalated", nextStage: "Tester", testCycles: 3, stages: recorded("Planner", "Architect", ...loop, ...loop, ...loop, ...loop) })).toEqual([
      "Planner: done, done", "Architect: done, done", "Implementer: done, done", "Reviewer: done, passed · Review 1/3", "Tester: blocked, bounced",
    ]);
    expect(ESCALATION_TEXT.TestLoopLimit).toBe("The tester bounced the change too many times. The task is flagged blocked and stays with the agent.");
    expect(isRetryableRun({ kind: "Pipeline", status: "Escalated" })).toBe(true);
  });

  test("Full StageLimit: the stage that was next is stopped and the outdated review is not done", () => {
    expect(view({ status: "Escalated", nextStage: "Implementer", testCycles: 1, stages: recorded(...FIRST_PASS, "Tester:Bounce") })).toEqual([
      "Planner: done, done", "Architect: done, done", "Implementer: blocked, stopped", "Reviewer: pending, not run again", "Tester: blocked, bounced",
    ]);
    // The review that was to run again reads stopped, not the bounce of the loop before.
    expect(view({ status: "Failed", nextStage: "Reviewer", reviewCycles: 1, stages: recorded("Planner", "Architect", "Implementer", "Reviewer:Bounce", "Implementer") }).slice(2, 4))
      .toEqual(["Implementer: done, done", "Reviewer: blocked, stopped"]);
  });

  test("Full succeeded and queued", () => {
    expect(view({ status: "Succeeded", stages: recorded(...FIRST_PASS, "Tester:Bounce", "Implementer", "Reviewer", "Tester"), testCycles: 1 })).toEqual([
      "Planner: done, done", "Architect: done, done", "Implementer: done, done", "Reviewer: done, passed · Review 1/3", "Tester: done, passed · Test 2/3",
    ]);
    expect(view({ status: "Queued", nextStage: "Planner" })).toEqual([
      "Planner: pending, queued", "Architect: pending, pending", "Implementer: pending, pending", "Reviewer: pending, pending", "Tester: pending, pending",
    ]);
    // Queued again after a Worker restart in the middle of a test loop.
    expect(view({ status: "Queued", nextStage: "Implementer", stages: recorded(...FIRST_PASS, "Tester:Bounce"), testCycles: 1 }).slice(2)).toEqual([
      "Implementer: pending, queued", "Reviewer: pending, pending", "Tester: pending, bounced",
    ]);
  });

  test("Minimal chips are unchanged through every loop state", () => {
    const minimal = (run: Partial<Run>) => view({ profile: "Minimal", ...run });
    const bounced = recorded("Planner", "Implementer", "Reviewer:Bounce");
    expect(minimal({ status: "Queued", nextStage: "Planner" })).toEqual(["Planner: pending, queued", "Implementer: pending, pending", "Reviewer: pending, pending"]);
    expect(minimal({ nextStage: "Reviewer", reviewCycles: 1, stages: [...bounced, ...recorded("Implementer")] }))
      .toEqual(["Planner: done, done", "Implementer: done, done", "Reviewer: running, running · Review 2/3"]);
    expect(minimal({ status: "Succeeded", stages: recorded("Planner", "Implementer", "Reviewer") }))
      .toEqual(["Planner: done, done", "Implementer: done, done", "Reviewer: done, passed · Review 1/3"]);
    expect(minimal({ status: "Escalated", nextStage: "Reviewer", reviewCycles: 3, stages: bounced }))
      .toEqual(["Planner: done, done", "Implementer: done, done", "Reviewer: blocked, bounced"]);
    expect(minimal({ status: "Escalated", nextStage: "Implementer", reviewCycles: 1, stages: bounced }))
      .toEqual(["Planner: done, done", "Implementer: done, done", "Reviewer: blocked, bounced"]);
    expect(minimal({ status: "Failed", nextStage: "Reviewer", reviewCycles: 1, stages: [...bounced, ...recorded("Implementer")] }))
      .toEqual(["Planner: done, done", "Implementer: done, done", "Reviewer: blocked, bounced"]);
    expect(minimal({ status: "Cancelled", nextStage: "Implementer", stages: recorded("Planner") }))
      .toEqual(["Planner: done, done", "Implementer: pending, not run", "Reviewer: pending, not run"]);
  });

  test("testLabel stays between 1 and the limit and falls back to 3", () => {
    expect(testLabel(0)).toBe("Test 1/3");
    expect(testLabel(1, 3)).toBe("Test 2/3");
    expect(testLabel(99, 3)).toBe("Test 3/3");
    expect(testLabel(0, 5)).toBe("Test 1/5");
    expect(testLabel(0, 0)).toBe("Test 1/1");
    for (const bad of [undefined, null, -1, 1.5, "2"]) expect(testLabel(bad, bad), String(bad)).toBe("Test 1/3");
  });

  test("board labels: Designing for the architect and Testing for the tester", () => {
    const label = (nextStage: Name) => stageChipLabel({ kind: "Pipeline", status: "Running", nextStage, reviewCycles: 1 });
    expect(label("Architect")).toBe("Designing");
    expect(label("Tester")).toBe("Testing");
  });

  test("the validation text splits into the server's fixed first line and the tester's words", () => {
    const line = "Static validation by the tester agent. No test was executed.";
    expect(splitTestSummary(`${line}\n\nTraced Charge.\n<b>Not</b> checked: delays.`)).toEqual({ headline: line, body: "Traced Charge.\n<b>Not</b> checked: delays." });
    expect(splitTestSummary("Tests not executed (container test execution is a later feature)"))
      .toEqual({ headline: "Tests not executed (container test execution is a later feature)", body: "" });
    expect(STATIC_VALIDATION_LABEL).toBe("Static validation, no test was executed");
  });
});

test.describe("activity.formatBytes", () => {
  const table: [number, string][] = [
    [0, "0 B"],
    [1, "1 B"],
    [1023, "1023 B"],
    [1024, "1 KB"],
    [1025, "1 KB"],
    [1536, "1.5 KB"],
    [245760, "240 KB"],
    [1048575, "1 MB"],
    [1048576, "1 MB"],
    [10 * 1024 * 1024, "10 MB"],
    [10 * 1024 * 1024 + 1, "10 MB"],
    [1024 ** 3, "1 GB"],
    [5 * 1024 ** 3, "5 GB"],
  ];
  for (const [bytes, expected] of table) test(`${bytes} -> ${expected}`, () => expect(formatBytes(bytes)).toBe(expected));

  test("negative, NaN and infinite values are 0 B", () => {
    expect(formatBytes(-5)).toBe("0 B");
    expect(formatBytes(Number.NaN)).toBe("0 B");
    expect(formatBytes(Number.POSITIVE_INFINITY)).toBe("0 B");
  });
});

test.describe("activity time formatting", () => {
  const now = Date.parse("2026-11-23T12:00:00Z");
  const table: [string, string][] = [
    ["2026-11-23T11:59:40Z", "just now"],
    ["2026-11-23T11:55:00Z", "5 min ago"],
    ["2026-11-23T09:00:00Z", "3 h ago"],
    ["2026-11-21T12:00:00Z", "2 d ago"],
    ["2026-11-10T12:00:00Z", "10 Nov 2026"],
    ["2026-11-23T12:30:00Z", "just now"],
    ["garbage", ""],
  ];
  for (const [iso, expected] of table) test(`${iso} -> "${expected}"`, () => expect(formatRelativeTime(iso, now)).toBe(expected));

  test("absolute time is UTC and invalid input is empty", () => {
    expect(formatAbsoluteTime("2026-11-23T12:00:00Z")).toBe("23 Nov 2026, 12:00 UTC");
    expect(formatAbsoluteTime("garbage")).toBe("");
    expect(formatDateUtc("2026-10-12T23:59:00Z")).toBe("12 Oct 2026");
    expect(formatDateUtc("garbage")).toBe("");
  });
});

// The timeline chip of task 3.5a O9: "<model> \u00b7 <n> tokens \u00b7 <cost>", each part only when present (cases listed in ws4-report.md).
test.describe("activity.describeActivityChip and formatEstimatedCost", () => {
  const tokenUsage = { input: 1000, output: 200, total: 1200 };

  test("tokens only (a 3.4 entry)", () => {
    expect(describeActivityChip({ tokenUsage })).toBe("1200 tokens");
    expect(describeActivityChip({ tokenUsage, model: null, estimatedCostUsd: null })).toBe("1200 tokens");
  });

  test("model, tokens and cost: 0 reads as local, a priced call shows four decimals", () => {
    expect(describeActivityChip({ tokenUsage, model: "qwen2.5:3b", estimatedCostUsd: 0 })).toBe("qwen2.5:3b \u00b7 1200 tokens \u00b7 local");
    expect(describeActivityChip({ tokenUsage, model: "m", estimatedCostUsd: 0.0123 })).toBe("m \u00b7 1200 tokens \u00b7 $0.0123");
    expect(describeActivityChip({ tokenUsage, model: "m", estimatedCostUsd: 0.00001 })).toBe("m \u00b7 1200 tokens \u00b7 <$0.0001");
  });

  const costs: [unknown, string | undefined][] = [
    [0, "local"],
    [0.0001, "$0.0001"],
    [0.00001, "<$0.0001"],
    [0.0123, "$0.0123"],
    [12.5, "$12.5000"],
    [null, undefined],
    [undefined, undefined],
    [-1, undefined],
    [Number.NaN, undefined],
    [Number.POSITIVE_INFINITY, undefined],
    ["0.5", undefined],
  ];
  for (const [cost, expected] of costs) {
    test(`cost ${typeof cost === "string" ? `"${cost}"` : String(cost)} -> ${expected ?? "no cost part"}`, () => {
      expect(formatEstimatedCost(cost)).toBe(expected);
      expect(describeActivityChip({ tokenUsage, estimatedCostUsd: cost })).toBe(expected ? `1200 tokens \u00b7 ${expected}` : "1200 tokens");
    });
  }

  test("a null, blank or non-string model is skipped and a padded one is trimmed", () => {
    for (const model of [null, undefined, "", "   ", 42, {}]) expect(describeActivityChip({ tokenUsage, model })).toBe("1200 tokens");
    expect(describeActivityChip({ tokenUsage, model: "  llama3.2:3b " })).toBe("llama3.2:3b \u00b7 1200 tokens");
  });

  test("a model without token usage still gives a chip; nothing at all gives none", () => {
    expect(describeActivityChip({ model: "qwen2.5:3b" })).toBe("qwen2.5:3b");
    expect(describeActivityChip({ tokenUsage: null, model: "qwen2.5:3b", estimatedCostUsd: 0 })).toBe("qwen2.5:3b \u00b7 local");
    expect(describeActivityChip({})).toBe("");
    expect(describeActivityChip({ tokenUsage: null, model: null, estimatedCostUsd: null })).toBe("");
  });
});

test.describe("agent hand-over pure helpers (P3, C13, P10)", () => {
  const ready = { projectArchived: false, providerMissing: false, repository: { syncStatus: "Succeeded", lastSyncedAt: "2026-12-04T10:00:00Z" }, taskStatus: "ToDo", blocked: false, hasActiveRun: false } as const;

  test("hand-over blockers list every failing pre-check in the server's C13 order", () => {
    expect(handoverBlockers({ ...ready })).toEqual([]);
    expect(handoverBlockers({ ...ready, taskStatus: "Doing" })).toEqual([]);
    const all = handoverBlockers({ projectArchived: true, providerMissing: true, repository: null, taskStatus: "Backlog", blocked: true, hasActiveRun: true });
    expect(all.map((b) => b.code)).toEqual([
      "Projects.Archived", "Agents.ProviderNotConfigured", "Projects.RepositoryNotSynced", "Tasks.AgentHandoverNotAllowed", "Tasks.Blocked", "Agents.RunAlreadyActive",
    ]);
    for (const blocker of all) expect(blocker.text.trim()).not.toBe("");
    expect(handoverBlockers({ ...ready, repository: { syncStatus: "NeverSynced", lastSyncedAt: null } as never }).map((b) => b.code)).toEqual(["Projects.RepositoryNotSynced"]);
  });

  test("hand-over blockers never report an input that is not known yet", () => {
    expect(handoverBlockers({ taskStatus: "ToDo", blocked: false, hasActiveRun: false })).toEqual([]);
    expect(handoverBlockers({ ...ready, projectArchived: undefined, providerMissing: undefined, repository: undefined })).toEqual([]);
  });

  test("the missing-context question is the newest planner or implementer question, trimmed", () => {
    const planner = (missingContext: string | null) => ({ planner: { plan: "p", steps: [], filesToRead: [], filesToChange: [], missingContext }, implementer: null, reviewer: null });
    const implementer = (missingContext: string | null) => ({ planner: null, implementer: { notes: "", edits: [], missingContext }, reviewer: null });
    const stage = (detail: unknown) => ({ stage: "Planner", cycle: 1, outcome: "MissingContext", findings: [], tokens: { input: 0, output: 0, total: 0 }, at: "2026-12-04T10:00:00Z", detail }) as never;
    expect(missingContextQuestion([stage(planner("  Which file holds the greeting?  "))])).toBe("Which file holds the greeting?");
    expect(missingContextQuestion([stage(planner("Old question here")), stage(implementer("Newer question here"))])).toBe("Newer question here");
    expect(missingContextQuestion([stage(planner("Asked first")), stage(implementer("   "))])).toBe("Asked first");
    expect(missingContextQuestion([stage(null)])).toBeUndefined();
    expect(missingContextQuestion(null)).toBeUndefined();
  });
});

test.describe("post-3.8 pure helpers (F1, F4)", () => {
  test("section defaults per F1", () => {
    expect(sectionDefaults("description")).toBe(true);
    expect(sectionDefaults("attachments")).toBe(true);
    expect(sectionDefaults("refinement", { taskStatus: "Backlog" })).toBe(true);
    expect(sectionDefaults("refinement", { taskStatus: "ToDo" })).toBe(false);
    expect(sectionDefaults("agent-run", { runActive: true })).toBe(true);
    expect(sectionDefaults("agent-run", { runActive: false })).toBe(false);
    expect(sectionDefaults("proposal", { taskStatus: "Review" })).toBe(true);
    expect(sectionDefaults("proposal", { taskStatus: "Done" })).toBe(false);
    expect(sectionDefaults("proposal", { taskStatus: "Doing", runSucceeded: true })).toBe(true);
    expect(sectionDefaults("proposal", { taskStatus: "Doing", runSucceeded: false })).toBe(false);
    expect(sectionDefaults("proposal", { taskStatus: "ToDo", runSucceeded: true })).toBe(false);
    for (const id of ["memory", "comments", "activity", "links"] as SectionId[]) {
      expect(isCountSection(id), id).toBe(true);
      expect(sectionDefaults(id), id).toBeUndefined();
      expect(sectionDefaults(id, { count: 0 }), id).toBe(true);
      expect(sectionDefaults(id, { count: 3 }), id).toBe(true);
      expect(sectionDefaults(id, { count: 4 }), id).toBe(false);
    }
    for (const id of ["description", "attachments", "refinement", "agent-run", "proposal"] as SectionId[]) expect(isCountSection(id), id).toBe(false);
    expect(sectionStorageKey("u1", "comments")).toBe("taskpilot.section.u1.comments");
  });

  test("retryDisabledReason cases", () => {
    const run = { id: "r1", kind: "Pipeline" as const, status: "Escalated" as const };
    const task = { status: "Doing" as const, assignee: { kind: "Agent" as const, userId: null }, blocked: null };
    const user = { id: "u1" };
    const repository = { syncStatus: "Succeeded" as const, lastSyncedAt: "2026-12-07T10:00:00Z" };
    const ctx = { runs: [run], repository };
    expect(retryDisabledReason(run, task, user, ctx)).toBeNull();
    for (const status of ["Failed", "Cancelled"] as const) expect(isRetryableRun({ kind: "Pipeline", status })).toBe(true);
    for (const status of ["Queued", "Running", "Succeeded"] as const) expect(isRetryableRun({ kind: "Pipeline", status })).toBe(false);
    expect(isRetryableRun({ kind: "Analyst", status: "Failed" })).toBe(false);
    expect(retryDisabledReason(run, task, null, ctx)).toBe("Sign in to retry.");
    expect(retryDisabledReason(run, task, user, { ...ctx, projectArchived: true })).toBe("The project is archived.");
    expect(retryDisabledReason({ ...run, status: "Succeeded" }, task, user, ctx)).toBe("Only a failed, escalated or cancelled pipeline run can be retried.");
    expect(retryDisabledReason(run, task, user, { ...ctx, runs: [{ id: "r2", status: "Failed" }, run] })).toBe("A newer run exists for this task.");
    expect(retryDisabledReason(run, task, user, { ...ctx, runs: [{ id: "r2", status: "Running" }, run] })).toBe("An agent run is already active on this task.");
    expect(retryDisabledReason(run, { ...task, assignee: null }, user, ctx)).toBe("The task is no longer assigned to the AI Agent.");
    expect(retryDisabledReason(run, task, user, { ...ctx, providerMissing: true })).toContain("No AI provider is configured.");
    for (const repo of [null, { ...repository, lastSyncedAt: null }]) {
      expect(retryDisabledReason(run, task, user, { ...ctx, repository: repo })).toBe("The project needs a linked repository with a successful sync.");
    }
    // A later sync that is pending or failed does not count: every move to Done queues one (ADR 0160).
    for (const syncStatus of ["Queued", "Syncing", "Failed"] as const) {
      expect(retryDisabledReason(run, task, user, { ...ctx, repository: { ...repository, syncStatus } })).toBeNull();
    }
    for (const status of ["Backlog", "Done"] as const) {
      expect(retryDisabledReason(run, { ...task, status }, user, ctx)).toBe("Only a task in ToDo, Doing or Review can be retried.");
    }
    const blocked = (setByAgent: boolean) => ({ ...task, blocked: { setByAgent } as never });
    expect(retryDisabledReason(run, blocked(true), user, ctx)).toBeNull();
    expect(retryDisabledReason(run, blocked(false), user, ctx)).toBe("A person blocked this task. Clear the block first.");
  });

  test("analystRetryDisabledReason cases", () => {
    const task = { status: "Backlog" as const, blocked: null };
    const rounds = [{ id: "r1" }];
    expect(analystRetryDisabledReason(task, rounds, false)).toBeNull();
    // The automatic round limit does not stop a manual retry (the total cap is the server's 409).
    expect(analystRetryDisabledReason(task, rounds, false, "Refinement.MaxRoundsReached")).toBeNull();
    expect(analystRetryDisabledReason(task, rounds, false, "Projects.Archived")).toBe("The project is archived.");
    expect(analystRetryDisabledReason(task, rounds, false, "Agents.ProviderNotConfigured")).toContain("No AI provider is configured.");
    const refused = "Only unblocked tasks in Backlog can be refined.";
    expect(analystRetryDisabledReason({ ...task, status: "ToDo" }, rounds, false)).toBe(refused);
    expect(analystRetryDisabledReason({ ...task, blocked: {} as never }, rounds, false)).toBe(refused);
    expect(analystRetryDisabledReason(task, rounds, true)).toBe("The analyst is already working on this task.");
    expect(analystRetryDisabledReason(task, [], false)).toBe("Ask the analyst first.");
  });
});

// Admin "AI provider" form, Claude Code (CLI) (ADR 0152).
const claudeForm: AiProviderFormValues = {
  kind: "ClaudeCodeCli",
  model: " sonnet ",
  endpoint: "http://ollama:11434",
  maxTokens: "100000",
  apiKey: "placeholder-credential",
  credentialKind: "OAuthToken",
  maxUsd: " 0.25 ",
};

test("claude code form maps credential kind and max usd", () => {
  expect(toConfigureRequest(claudeForm)).toMatchObject({ kind: "ClaudeCodeCli", model: "sonnet", credentialKind: "OAuthToken", maxUsdPerCall: 0.25, maxTokensPerRun: 100000 });
  expect(toConfigureRequest({ ...claudeForm, credentialKind: "ApiKey", maxUsd: "" })).toMatchObject({ credentialKind: "ApiKey", maxUsdPerCall: null });
});

test("claude code form omits empty credential", () => {
  expect(toConfigureRequest({ ...claudeForm, apiKey: "" })).not.toHaveProperty("apiKey");
  expect(toConfigureRequest(claudeForm).apiKey).toBe("placeholder-credential");
});

test("claude code form hides endpoint", () => {
  expect(toConfigureRequest(claudeForm).endpoint).toBeNull();
  const ollama = toConfigureRequest({ ...claudeForm, kind: "Ollama" });
  expect(ollama.endpoint).toBe("http://ollama:11434");
  for (const key of ["apiKey", "credentialKind", "maxUsdPerCall"]) expect(ollama).not.toHaveProperty(key);
});

test.describe("delivery to Git (G2, G3, G8, C6, C9, C12)", () => {
  const now = Date.parse("2026-12-27T12:00:00Z");
  const SHA = "7fd1a60b01f91b314f59955a4e4d4e80d8edf11d";
  const delivery = (extra: object = {}): AgentRunDelivery => ({
    status: "Pending", branch: "tp-12-retry", targetBranch: "main", commitSha: null, pullRequestNumber: null, pullRequestUrl: null,
    failureCode: null, updatedAt: "2026-12-27T11:59:00Z", ...extra,
  });
  const PR = { pullRequestNumber: 12, pullRequestUrl: "https://github.com/org/repo/pull/12" };
  // Written here independently of the module: the codes of AgentDeliveryFailure.cs.
  const PUSH_CODES = [
    "PushNotAllowed", "DefaultBranchRefused", "CiFileRefused", "BaseNotAvailable", "PatchMismatch", "AuthenticationFailed", "PermissionDenied",
    "RepositoryNotFound", "HostNotAllowed", "PushRejected", "RepositoryTooLarge", "NetworkError", "TimedOut", "Interrupted", "Unexpected",
  ];
  const PULL_REQUEST_CODES = ["PullRequestPermissionDenied", "PullRequestRejected", "RateLimited", "PullRequestUnavailable", "Interrupted", "Unexpected"];

  test("delivery line for each status", () => {
    const line = (extra: object) => { const v = describeDelivery(delivery(extra)); return [v.label, v.tone, v.text]; };
    expect(line({})).toEqual(["Delivering", "agent", "Pushing the commit to the repository."]);
    expect(line({ status: "Pushed", commitSha: SHA })).toEqual(["Pushed", "agent", "Pushed. The pull request is being created."]);
    expect(line({ status: "Delivered", commitSha: SHA, ...PR })).toEqual(["Delivered", "success", "Review and merge the change in the pull request."]);
    expect(line({ status: "Delivered", commitSha: SHA })).toEqual(["Delivered", "success", "Pushed. TaskPilot cannot open pull requests on this host: open one there."]);
    expect(line({ status: "Conflict", failureCode: "BranchMoved" })).toEqual(["Conflict", "warning",
      "The branch changed while the agent was working. Run the agent again. Move the task to Doing, reassign it to a person, then hand it over to the agent again."]);
    expect(line({ status: "Failed", failureCode: "PermissionDenied" })).toEqual(["Failed", "danger",
      "The stored token may not push. Give it write permission or replace it in the project settings, then retry."]);
  });

  for (const code of PUSH_CODES) {
    test(`delivery line for the failure ${code}`, () => {
      const text = DELIVERY_FAILURE_TEXT[code as keyof typeof DELIVERY_FAILURE_TEXT];
      const lost = ["TimedOut", "NetworkError", "Interrupted"].includes(code);
      expect(describeDelivery(delivery({ status: "Failed", failureCode: code })).text)
        .toBe(lost ? `${text} The commit may have arrived in the repository: “Retry delivery” finds out.` : text);
      // Every text says what the user can do next.
      expect(text).toMatch(/retry|run the agent again|download the patch/i);
    });
  }

  for (const code of PULL_REQUEST_CODES) {
    test(`delivery line for a pushed commit with the failure ${code}`, () => {
      const text = DELIVERY_FAILURE_TEXT[code as keyof typeof DELIVERY_FAILURE_TEXT];
      expect(describeDelivery(delivery({ status: "Pushed", commitSha: SHA, failureCode: code }))).toEqual({
        label: "Pushed", tone: "warning", text: `Pushed. The pull request could not be created. ${text}`,
      });
      expect(text).toMatch(/retry/i);
    });
  }

  test("every failure code has its own text", () => {
    const codes = Object.keys(DELIVERY_FAILURE_TEXT);
    expect(codes.sort()).toEqual([...new Set(["BranchMoved", ...PUSH_CODES, ...PULL_REQUEST_CODES])].sort());
    expect(new Set(Object.values(DELIVERY_FAILURE_TEXT)).size).toBe(codes.length);
  });

  test("an unknown failure code and an unknown status get a general sentence, no retry and no polling", () => {
    for (const code of ["FutureCode", "toString", "", null, undefined, 7]) expect(deliveryFailureText(code), String(code)).toBe(GENERIC_FAILURE_TEXT);
    expect(describeDelivery(delivery({ status: "Failed", failureCode: "FutureCode" })).text).toBe(GENERIC_FAILURE_TEXT);
    const unknown = delivery({ status: "Merged" });
    expect(describeDelivery(unknown)).toEqual({ label: "Unknown", tone: "neutral", text: "This page does not know the state of the delivery. Reload the page." });
    expect(canRetryDelivery(unknown, now)).toBe(false);
    expect(deliveryPollInterval(unknown)).toBe(false);
  });

  test("the retry button is offered for Failed, Pushed with a failure and a lost delivery only", () => {
    const can = (extra: object) => canRetryDelivery(delivery(extra), now);
    expect(can({ status: "Failed", failureCode: "TimedOut" })).toBe(true);
    expect(can({ status: "Pushed", commitSha: SHA, failureCode: "RateLimited" })).toBe(true);
    expect(can({})).toBe(false);
    expect(can({ status: "Pushed", commitSha: SHA })).toBe(false);
    expect(can({ status: "Delivered", commitSha: SHA, ...PR })).toBe(false);
    expect(can({ status: "Conflict", failureCode: "BranchMoved" })).toBe(false);
    expect(canRetryDelivery(null, now)).toBe(false);
    // Open, but nothing has moved it for longer than any attempt may take.
    const at = (age: number) => new Date(now - age).toISOString();
    for (const status of ["Pending", "Pushed"]) {
      expect(can({ status, updatedAt: at(DELIVERY_STALE_MS) })).toBe(false);
      expect(can({ status, updatedAt: at(DELIVERY_STALE_MS + 1) })).toBe(true);
    }
    expect(can({ status: "Conflict", failureCode: "BranchMoved", updatedAt: at(DELIVERY_STALE_MS + 1) })).toBe(false);
  });

  test("the retry button is disabled with the server's reasons in its order", () => {
    const on = { allowAgentPush: true };
    expect(deliveryRetryDisabledReason({ repository: on, projectArchived: false, hasActiveRun: false })).toBeNull();
    expect(deliveryRetryDisabledReason({})).toBeNull();
    expect(deliveryRetryDisabledReason({ projectArchived: true, repository: null, hasActiveRun: true })).toBe("The project is archived.");
    for (const repository of [null, { allowAgentPush: false }]) {
      expect(deliveryRetryDisabledReason({ repository, hasActiveRun: true })).toBe("Allow agents to push in the project settings first.");
    }
    expect(deliveryRetryDisabledReason({ repository: on, hasActiveRun: true })).toBe("An agent run is active on this task.");
  });

  test("polling goes on while an attempt has work to do and stops on every final state", () => {
    expect(deliveryPollInterval(delivery())).toBe(DELIVERY_POLL_MS);
    expect(deliveryPollInterval(delivery({ status: "Pushed", commitSha: SHA }))).toBe(DELIVERY_POLL_MS);
    for (const final of [
      { status: "Delivered", ...PR }, { status: "Conflict", failureCode: "BranchMoved" }, { status: "Failed", failureCode: "Unexpected" },
      { status: "Pushed", failureCode: "PullRequestRejected" },
    ]) expect(deliveryPollInterval(delivery(final)), final.status).toBe(false);
    expect(deliveryPollInterval(null)).toBe(false);
    expect(deliveryPollInterval(undefined)).toBe(false);
  });

  test("git apply is shown only without a pushed commit", () => {
    for (const none of [null, undefined, delivery(), delivery({ status: "Failed", failureCode: "TimedOut" }), delivery({ status: "Conflict", failureCode: "BranchMoved" })]) {
      expect(hasPushedCommit(none)).toBe(false);
    }
    for (const status of ["Pushed", "Delivered"]) expect(hasPushedCommit(delivery({ status, commitSha: SHA })), status).toBe(true);
    expect(proposalNote(null)).toBe("Applying the patch to the repository is done by a human.");
    expect(proposalNote(delivery())).toBe("The agent is delivering this change to the repository.");
    expect(proposalNote(delivery({ status: "Failed", failureCode: "PermissionDenied" }))).toBe("TaskPilot has not confirmed a pushed commit. Check the branch before you apply the patch yourself.");
    expect(proposalNote(delivery({ status: "Delivered", commitSha: SHA }))).toBe("The agent pushed this change. The patch stays available as a download.");
  });

  test("a pull request is a link only over https on the host of the linked repository", () => {
    const host = repositoryHost({ url: "https://GitHub.com/org/repo.git" });
    expect(host).toBe("github.com");
    expect(pullRequestHref(PR.pullRequestUrl, host)).toBe(PR.pullRequestUrl);
    for (const url of [
      "http://github.com/org/repo/pull/12", "https://evil.example/pull/12", "https://github.com.evil.example/pull/12", "https://gist.github.com/pull/12",
      "https://github.com:8443/pull/12", "https://github.com@evil.example/pull/12", "https://user:pw@github.com/pull/12", "javascript:alert(1)",
      "javascript://github.com/%0aalert(1)", "data:text/html,x", "//github.com/pull/12", "/pull/12", "https:github.com/pull/12", "", null, undefined, 12,
    ]) expect(pullRequestHref(url, host), String(url)).toBeUndefined();
    // Unknown link: text until the host is known.
    expect(pullRequestHref(PR.pullRequestUrl, undefined)).toBeUndefined();
    expect(repositoryHost(null)).toBeUndefined();
    expect(repositoryHost({ url: "not a url" })).toBeUndefined();
    expect(pullRequestHref("https://git.example:8443/pr/3", repositoryHost({ url: "https://git.example:8443/r.git" }))).toBe("https://git.example:8443/pr/3");
  });

  test("the card chip names the pull request and its task, in Review only", () => {
    const chip = (extra: object) => pullRequestChip(card("Review", { key: "TP-3", delivery: { status: "Delivered", ...PR }, ...extra }), "github.com");
    expect(chip({})).toEqual({ label: "Pull request #12", name: "Pull request #12 of TP-3, opens in a new tab", href: PR.pullRequestUrl });
    expect(chip({ delivery: { status: "Delivered", ...PR, pullRequestUrl: "javascript:alert(1)" } })).toMatchObject({ label: "Pull request #12", href: undefined });
    for (const none of [null, undefined, { status: "Pushed", pullRequestNumber: null, pullRequestUrl: null }]) expect(chip({ delivery: none })).toBeUndefined();
    for (const status of ["Backlog", "ToDo", "Doing", "Done"]) expect(chip({ status }), status).toBeUndefined();
    for (const bad of [0, -1, 1.5, "12", null]) expect(pullRequestLabel(bad), String(bad)).toBe("Pull request");
  });

  const link = { url: "https://github.com/org/repo.git", defaultBranch: "main", allowAgentPush: true };

  test("hand-over sentence with push on, push off and an unknown repository", () => {
    expect(handoverDeliveryText(link, " tp-1 ", [])).toEqual(["Changes will be pushed to tp-1 and a pull request will be opened."]);
    expect(handoverDeliveryText({ ...link, url: "https://git.example/r.git" }, "tp-1", [])).toEqual(["Changes will be pushed to tp-1. TaskPilot cannot open pull requests on git.example."]);
    expect(handoverDeliveryText({ ...link, allowAgentPush: false }, "tp-1", ["tp-1"])).toEqual(["Changes stay in TaskPilot as a patch."]);
    expect(handoverDeliveryText(link, "  ", [])).toEqual([]);
    for (const none of [null, undefined]) expect(handoverDeliveryText(none, "tp-1", [])).toEqual([]);
  });

  test("hand-over to an existing branch says that commits are added to it", () => {
    expect(handoverDeliveryText(link, "tp-1", ["main", "tp-1"])[1]).toBe("The agent will add commits to this existing branch.");
    expect(handoverDeliveryText(link, "TP-1", ["main", "tp-1"])).toHaveLength(1);
  });

  test("hand-over to the default branch is refused only with push on, compared exactly", () => {
    expect(defaultBranchError(link, " main ")).toBe(DEFAULT_BRANCH_REFUSED);
    expect(handoverDeliveryText(link, "main", ["main"])).toEqual([]);
    expect(defaultBranchError(link, "Main")).toBeUndefined();
    expect(defaultBranchError(link, "tp-1")).toBeUndefined();
    expect(defaultBranchError({ ...link, allowAgentPush: false }, "main")).toBeUndefined();
    for (const none of [null, undefined]) expect(defaultBranchError(none, "main")).toBeUndefined();
  });

  test("a new run waits for the delivery and for the sync of the last agent commit, with push on only", () => {
    const synced = { allowAgentPush: true, syncStatus: "Succeeded", lastSyncedAt: "2026-12-27T11:00:00Z" } as const;
    const pushed = delivery({ status: "Delivered", commitSha: SHA, ...PR });
    const check = (l: object, d: AgentRunDelivery | null, branch = "tp-12-retry") => newRunBlocker({ ...synced, ...l }, branch, [{ delivery: null }, { delivery: d }], now);
    expect(check({}, delivery())).toBe("Agents.DeliveryInProgress");
    expect(check({}, delivery({ updatedAt: "2026-12-27T10:00:00Z" }))).toBeNull();
    for (const syncStatus of ["Queued", "Syncing"]) {
      expect(check({ syncStatus }, pushed), syncStatus).toBe("Agents.DeliveredCommitNotSynced");
      expect(check({ syncStatus }, pushed, "another"), syncStatus).toBeNull();
      expect(check({ syncStatus, lastSyncedAt: "2026-12-27T11:59:30Z" }, pushed), syncStatus).toBeNull();
      expect(check({ syncStatus, allowAgentPush: false }, pushed), syncStatus).toBeNull();
    }
    // Not certain here: the server decides.
    for (const syncStatus of ["Succeeded", "Failed"]) expect(check({ syncStatus }, pushed), syncStatus).toBeNull();
    expect(check({ allowAgentPush: false }, delivery())).toBeNull();
    expect(check({}, null)).toBeNull();
    expect(newRunBlocker(undefined, "x", undefined, now)).toBeNull();
    const handover = { taskStatus: "Doing", blocked: true, hasActiveRun: false, repository: null } as const;
    expect(handoverBlockers({ ...handover, delivery: "Agents.DeliveryInProgress" }).map((b) => b.code))
      .toEqual(["Projects.RepositoryNotSynced", "Agents.DeliveryInProgress", "Tasks.Blocked"]);
  });

  test("CB-1: after a conflict a new run waits for the sync, and the reason does not name an agent commit", () => {
    const conflict = delivery({ status: "Conflict", failureCode: "BranchMoved" });
    const at = (syncStatus: "Queued" | "Syncing" | "Succeeded" | "Failed", lastSyncedAt: string | null = "2026-12-27T11:00:00Z") =>
      ({ allowAgentPush: true, defaultBranch: "main", syncStatus, lastSyncedAt }) as const;
    const runs = [{ delivery: null }, { delivery: conflict }];
    for (const syncStatus of ["Queued", "Syncing"] as const) {
      expect(newRunBlocker(at(syncStatus), "tp-12-retry", runs, now), syncStatus).toBe("Agents.DeliveredCommitNotSynced");
      expect(newRunBlocker(at(syncStatus), "another", runs, now), syncStatus).toBeNull();
      expect(newRunBlocker({ ...at(syncStatus), allowAgentPush: false }, "tp-12-retry", runs, now), syncStatus).toBeNull();
    }
    // No conflict, and a task without a branch.
    expect(newRunBlocker(at("Queued"), undefined, [{ delivery: null }], now)).toBeNull();
    expect(newRunBlocker(at("Queued"), null, runs, now)).toBeNull();
    // The sync has ended, or it is a later one.
    for (const link of [at("Succeeded", "2026-12-27T11:59:30Z"), at("Failed"), at("Queued", "2026-12-27T11:59:30Z")]) {
      expect(newRunBlocker(link, "tp-12-retry", runs, now)).toBeNull();
    }
    const text = "The repository is syncing the latest changes of the branch.";
    expect(notSyncedText(at("Queued"), runs)).toBe(text);
    expect(notSyncedText(at("Queued", null), runs)).toBe(text);
    const agentCommit = "The repository is syncing the last agent commit.";
    const pushed = delivery({ status: "Delivered", commitSha: SHA, ...PR });
    expect(notSyncedText(at("Queued"), [{ delivery: pushed }, { delivery: conflict }])).toBe(agentCommit);
    expect(notSyncedText(at("Queued", "2026-12-27T11:59:30Z"), runs)).toBe(agentCommit);
    expect(notSyncedText(undefined, undefined)).toBe(agentCommit);
    // The dialog and "Retry" show it.
    const code = "Agents.DeliveredCommitNotSynced" as const;
    const handover = { taskStatus: "Doing", blocked: false, hasActiveRun: false, delivery: code } as const;
    expect(handoverBlockers({ ...handover, notSyncedText: text })).toEqual([{ code, text }]);
    expect(handoverBlockers(handover)).toEqual([{ code, text: agentCommit }]);
    const run = { id: "r2", kind: "Pipeline" as const, status: "Failed" as const, delivery: null };
    const task = { status: "Doing" as const, assignee: { kind: "Agent" as const, userId: null }, blocked: null, workingBranch: "tp-12-retry" };
    expect(retryDisabledReason(run, task, { id: "u1" }, { runs: [run, { id: "r1", status: "Succeeded", delivery: conflict }], repository: at("Queued") })).toBe(text);
  });

  test("CB-2: without an answer of the repository nothing claims that there is no pushed commit", () => {
    for (const failureCode of ["TimedOut", "NetworkError", "Interrupted"]) {
      const lost = delivery({ status: "Failed", failureCode });
      expect(proposalNote(lost), failureCode).toBe(
        "The commit may have arrived in the repository: “Retry delivery” finds out. The patch stays available as a download.");
      expect(describeDelivery(lost).text, failureCode).toContain("The commit may have arrived in the repository: “Retry delivery” finds out.");
      expect(canRetryDelivery(lost, now), failureCode).toBe(true);
      expect(mayHavePushedCommit(delivery({ status: "Pushed", commitSha: SHA, failureCode })), failureCode).toBe(false);
    }
    for (const failureCode of ["PermissionDenied", "PushRejected", "Unexpected", "FutureCode", null]) {
      expect(mayHavePushedCommit(delivery({ status: "Failed", failureCode })), String(failureCode)).toBe(false);
    }
  });

  test("CB-6: the newest delivery of the task is shown when the newest run has none", () => {
    const none = { id: "r3", delivery: null };
    const second = { id: "r2", delivery: delivery({ status: "Pushed", commitSha: SHA, failureCode: "RateLimited" }) };
    const first = { id: "r1", delivery: delivery({ status: "Failed", failureCode: "TimedOut" }) };
    expect(earlierDeliveryRun([none, second, first], none)).toBe(second);
    expect(canRetryDelivery(second.delivery, now)).toBe(true);
    expect(earlierDeliveryRun([none, { id: "a1", delivery: null }, first], none)).toBe(first);
    // The newest run shows its own, and never an older one beside it.
    expect(earlierDeliveryRun([second, first], second)).toBeNull();
    // The polled run is newer than the list.
    expect(earlierDeliveryRun([{ id: "r2", delivery: null }, first], second)).toBeNull();
    expect(earlierDeliveryRun([none], none)).toBeNull();
    expect(earlierDeliveryRun(undefined, none)).toBeNull();
    expect(earlierDeliveryRun([first], null)).toBeNull();
    // A newer run exists, so the steps for a succeeded run do not apply.
    expect(describeDelivery(delivery({ status: "Conflict", failureCode: "BranchMoved" }), true).text)
      .toBe("The branch changed while the agent was working. Run the agent again.");
  });

  test("a run retry gives the same reasons with push on and none of them with push off", () => {
    const run = { id: "r2", kind: "Pipeline" as const, status: "Failed" as const, delivery: null };
    const task = { status: "Doing" as const, assignee: { kind: "Agent" as const, userId: null }, blocked: null, workingBranch: "tp-12-retry" };
    const reason = (allowAgentPush: boolean, d: AgentRunDelivery | null, extra: object = {}, syncStatus: "Queued" | "Succeeded" = "Succeeded") =>
      retryDisabledReason(run, { ...task, ...extra }, { id: "u1" }, {
        runs: [run, { id: "r1", status: "Succeeded", delivery: d }],
        repository: { syncStatus, lastSyncedAt: "2020-01-01T00:00:00Z", allowAgentPush, defaultBranch: "main" },
      });
    const open = delivery({ updatedAt: new Date().toISOString() });
    const pushed = delivery({ status: "Delivered", commitSha: SHA, ...PR });
    expect(reason(true, open)).toBe("The changes of the last agent run are still being delivered. Wait until the delivery ends.");
    expect(reason(true, pushed, {}, "Queued")).toBe("The repository is syncing the last agent commit.");
    expect(reason(true, null, { workingBranch: "main" })).toBe("The working branch is the default branch. Reassign the task to the agent with another branch.");
    expect(reason(true, pushed)).toBeNull();
    expect(reason(false, open)).toBeNull();
    expect(reason(false, pushed, { workingBranch: "main" }, "Queued")).toBeNull();
  });

  test("the syncing refusal shows the state of the sync", () => {
    const state = (extra: object) => describeSyncState({ syncStatus: "Queued", syncStale: false, lastSyncError: null, ...extra });
    expect(state({})).toBe("Sync state: queued. This updates by itself.");
    expect(state({ syncStatus: "Syncing" })).toBe("Sync state: syncing. This updates by itself.");
    expect(state({ syncStatus: "Failed", lastSyncError: "Timed out." })).toContain("Sync state: failed. Timed out. Select");
    expect(state({ syncStatus: "Succeeded" })).toBe("Sync state: succeeded. Try again.");
    expect(state({ syncStale: true })).toContain("longer than expected");
  });

  test("settings help names the token permissions of the host and the CI warning", () => {
    expect(pushPermissionHelp("github.com")).toContain("Contents (write) and Pull requests (write)");
    expect(pushPermissionHelp("gitlab.com")).toContain("api and write_repository");
    expect(pushPermissionHelp("bitbucket.org")).toContain("repository:write and pullrequest:write");
    expect(pushPermissionHelp("git.example")).toContain("cannot open pull requests on git.example");
    expect(pushPermissionHelp(undefined)).toBe("The token needs permission to write to the repository and to open pull requests.");
    expect(AGENT_PUSH_CI_WARNING).toContain("code that nobody has reviewed yet");
  });

  test("the settings switch follows the API: off without a token, with a new URL and with a removed token", () => {
    const stored = { url: link.url, hasCredentials: true, allowAgentPush: true };
    const input = { link: stored, url: link.url, token: "", removeToken: false, wanted: true };
    expect(agentPushSwitch(input)).toEqual({ checked: true });
    expect(agentPushSwitch({ ...input, url: " https://GITHUB.com:443/org/repo.git " })).toEqual({ checked: true });
    expect(agentPushSwitch({ ...input, url: "https://github.com/org/other.git", token: "t" })).toMatchObject({ checked: false, disabledReason: expect.stringContaining("Another repository URL") });
    expect(agentPushSwitch({ ...input, removeToken: true })).toMatchObject({ checked: false, disabledReason: expect.stringContaining("Without a token") });
    const none = { ...input, link: { ...stored, hasCredentials: false, allowAgentPush: false } };
    for (const l of [none.link, null]) {
      expect(agentPushSwitch({ ...none, link: l })).toMatchObject({ checked: false, disabledReason: expect.stringContaining("stored token") });
      expect(agentPushSwitch({ ...none, link: l, token: "t" })).toEqual({ checked: true });
    }
    // The request names the switch only when it changes.
    expect(agentPushRequest(input)).toEqual({});
    expect(agentPushRequest({ ...input, wanted: false })).toEqual({ allowAgentPush: false });
    expect(agentPushRequest({ ...input, removeToken: true })).toEqual({ allowAgentPush: false });
    expect(agentPushRequest({ ...none, wanted: false })).toEqual({});
    expect(agentPushRequest({ ...none, link: null, token: "t" })).toEqual({ allowAgentPush: true });
  });

  test("timeline sentences of the two delivery entries", () => {
    const delivered = { v: 1, runId: "r1", branch: "tp-12-retry", commit: "7fd1a60" };
    expect(describeActivity(entry("AgentChangesDelivered", { ...delivered, ...PR }))).toEqual({
      sentence: "pushed commit 7fd1a60 to tp-12-retry", pullRequest: { number: 12, url: PR.pullRequestUrl }, known: true,
    });
    expect(describeActivity(entry("AgentChangesDelivered", delivered))).toEqual({ sentence: "pushed commit 7fd1a60 to tp-12-retry", known: true });
    expect(sentence("AgentChangesDelivered", "")).toBe("pushed the change to the repository");
    const failed = (status: string, failureCode: string) => sentence("AgentDeliveryFailed", { v: 1, runId: "r1", status, failureCode });
    expect(failed("Conflict", "BranchMoved")).toBe("could not deliver the change: The branch changed while the agent was working. Run the agent again.");
    expect(failed("Failed", "TimedOut")).toBe(`could not deliver the change: ${DELIVERY_FAILURE_TEXT.TimedOut}`);
    expect(failed("Pushed", "RateLimited")).toBe(`pushed the change but could not create the pull request: ${DELIVERY_FAILURE_TEXT.RateLimited}`);
    expect(failed("Failed", "FutureCode")).toBe(`could not deliver the change: ${GENERIC_FAILURE_TEXT}`);
    expect(sentence("AgentDeliveryFailed", { v: 1 })).toBe("could not deliver the change");
    for (const type of ["AgentChangesDelivered", "AgentDeliveryFailed"]) expect(sentence(type, { v: 2 })).toBe(GENERIC_SENTENCE);
  });
});
