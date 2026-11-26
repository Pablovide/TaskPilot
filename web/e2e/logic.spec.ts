import { expect, test } from "@playwright/test";
import type { Board, TaskCard, TaskStatus } from "../src/lib/api/types";
import { moveCardInBoard, replaceCardVersion } from "../src/lib/board/cache";
import { MIN_GAP, fullIndexFromVisible, positionAt } from "../src/lib/board/position";
import { GENERIC_SENTENCE, describeActivity, describeActivityChip, formatAbsoluteTime, formatEstimatedCost, formatBytes, formatDateUtc, formatRelativeTime, parseActivityData } from "../src/lib/activity";
import { COLUMN_ORDER, REASON_BLOCKED, REASON_DONE, REASON_NOT_ALLOWED, canDrop, isForward } from "../src/lib/board/transitions";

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
        if (from === "Done") {
          expect(result).toEqual({ ok: false, reason: REASON_DONE });
        } else if (from === to) {
          expect(result).toEqual({ ok: true });
        } else if (FOR_DRAG_VALID.has(`${from}>${to}`)) {
          expect(result.ok).toBe(true);
        } else {
          expect(result).toEqual({ ok: false, reason: REASON_NOT_ALLOWED });
        }
      });
    }
  }

  test("exactly the 8 ForDrag pairs are valid across columns", () => {
    const valid: string[] = [];
    for (const from of COLUMN_ORDER) for (const to of COLUMN_ORDER) if (from !== to && from !== "Done" && canDrop(card(from), to).ok) valid.push(`${from}>${to}`);
    expect(new Set(valid)).toEqual(FOR_DRAG_VALID);
    expect(valid).toHaveLength(8);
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
    ["AgentRunFinished", "reserved type", { v: 1 }, "finished an agent run"],
  ];
  for (const [type, label, data, expected] of cases) {
    test(`${type} (${label}) -> "${expected}"`, () => {
      const view = describeActivity(entry(type, data));
      expect(view.sentence).toBe(expected);
      expect(view.known).toBe(true);
    });
  }

  test("all 15 ActivityTypes have a case", () => {
    const all = [
      "TaskCreated", "StatusChanged", "Assigned", "Reassigned", "Blocked", "Unblocked", "CommentAdded",
      "RefinementEvaluated", "AgentRunStarted", "AgentRunFinished",
      "DetailsEdited", "CommentEdited", "AttachmentAdded", "LinkAdded", "LinkRemoved",
    ];
    expect(all).toHaveLength(15);
    const covered = new Set(cases.map(([type]) => type));
    for (const type of all) expect(covered, type).toContain(type);
  });

  test("comment entries expose the comment id for the #comment-<id> link", () => {
    expect(describeActivity(entry("CommentAdded", { v: 1, commentId: "c1" })).commentId).toBe("c1");
    expect(describeActivity(entry("CommentEdited", { v: 1, commentId: "c2" })).commentId).toBe("c2");
    expect(describeActivity(entry("CommentAdded", { v: 1 })).commentId).toBeUndefined();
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

// The timeline chip of task 3.5a O9: "<model> · <n> tokens · <cost>", each part only when present (cases listed in ws4-report.md).
test.describe("activity.describeActivityChip and formatEstimatedCost", () => {
  const tokenUsage = { input: 1000, output: 200, total: 1200 };

  test("tokens only (a 3.4 entry)", () => {
    expect(describeActivityChip({ tokenUsage })).toBe("1200 tokens");
    expect(describeActivityChip({ tokenUsage, model: null, estimatedCostUsd: null })).toBe("1200 tokens");
  });

  test("model, tokens and cost: 0 reads as local, a priced call shows four decimals", () => {
    expect(describeActivityChip({ tokenUsage, model: "qwen2.5:3b", estimatedCostUsd: 0 })).toBe("qwen2.5:3b · 1200 tokens · local");
    expect(describeActivityChip({ tokenUsage, model: "m", estimatedCostUsd: 0.0123 })).toBe("m · 1200 tokens · $0.0123");
    expect(describeActivityChip({ tokenUsage, model: "m", estimatedCostUsd: 0.00001 })).toBe("m · 1200 tokens · <$0.0001");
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
      expect(describeActivityChip({ tokenUsage, estimatedCostUsd: cost })).toBe(expected ? `1200 tokens · ${expected}` : "1200 tokens");
    });
  }

  test("a null, blank or non-string model is skipped and a padded one is trimmed", () => {
    for (const model of [null, undefined, "", "   ", 42, {}]) expect(describeActivityChip({ tokenUsage, model })).toBe("1200 tokens");
    expect(describeActivityChip({ tokenUsage, model: "  llama3.2:3b " })).toBe("llama3.2:3b · 1200 tokens");
  });

  test("a model without token usage still gives a chip; nothing at all gives none", () => {
    expect(describeActivityChip({ model: "qwen2.5:3b" })).toBe("qwen2.5:3b");
    expect(describeActivityChip({ tokenUsage: null, model: "qwen2.5:3b", estimatedCostUsd: 0 })).toBe("qwen2.5:3b · local");
    expect(describeActivityChip({})).toBe("");
    expect(describeActivityChip({ tokenUsage: null, model: null, estimatedCostUsd: null })).toBe("");
  });
});
