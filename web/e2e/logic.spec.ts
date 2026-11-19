import { expect, test } from "@playwright/test";
import type { Board, TaskCard, TaskStatus } from "../src/lib/api/types";
import { moveCardInBoard, replaceCardVersion } from "../src/lib/board/cache";
import { MIN_GAP, fullIndexFromVisible, positionAt } from "../src/lib/board/position";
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
