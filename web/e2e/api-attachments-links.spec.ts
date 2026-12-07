import { expect, test, type APIRequestContext, type APIResponse } from "@playwright/test";
import {
  API,
  MAX_ATTACHMENT_BYTES,
  MERGE_PATCH,
  apiActivity,
  apiAddLink,
  apiAssign,
  apiBlock,
  apiCreateTask,
  apiGetTask,
  apiMove,
  apiPatch,
  apiRemoveAttachment,
  apiRemoveLink,
  apiUpload,
  archiveProject,
  as,
  createThrowawayProject,
  currentEtag,
  etagOf,
  kanbanSessions,
  makeBuffer,
  sfx,
  type Json,
  type KanbanSessions,
  type ThrowawayProject,
} from "./support";

// API-level E2E of attachments, links and the activity history (task 3.4, A10, ADR 0093) against the running stack, through the Next proxy.
// Like api-kanban.spec.ts it works in projects of its own (a throwaway project with ada and grace as members; the outsider has no access)
// and every test creates its own tasks, so nothing depends on another test's data or order.
let s: KanbanSessions;
let project: ThrowawayProject;
let other: ThrowawayProject;

test.beforeAll(async ({ playwright, baseURL }) => {
  test.setTimeout(150_000);
  const ctx = await playwright.request.newContext({ baseURL });
  s = await kanbanSessions(ctx);
  project = await createThrowawayProject(ctx, s.admin, [s.ada, s.grace]);
  other = await createThrowawayProject(ctx, s.admin, [s.ada]);
  await ctx.dispose();
});

test.afterAll(async ({ playwright, baseURL }) => {
  const ctx = await playwright.request.newContext({ baseURL });
  await archiveProject(ctx, s.admin, project.id);
  await archiveProject(ctx, s.admin, other.id);
  await ctx.dispose();
});

const label = (what: string) => `E2E ${what} ${sfx()}`;

async function newTask(request: APIRequestContext, what = "task", projectId = project.id) {
  const created = await apiCreateTask(request, s.ada, projectId, label(what));
  return { id: created.task.id as string, key: created.task.key as string, title: created.task.title as string, etag: created.etag };
}

async function expectProblem(res: APIResponse, status: number, code: string) {
  expect(res.status(), await res.text()).toBe(status);
  expect(res.headers()["content-type"]).toContain("application/problem+json");
  const body = (await res.json()) as Json;
  expect(body.code).toBe(code);
  return body;
}

const pdf = (buffer: Buffer, name = "design.pdf") => ({ name, mimeType: "application/pdf", buffer });

test.describe("attachments", () => {
  test("upload -> list -> download: bytes equal, headers right, non-ASCII name", async ({ request }) => {
    const t = await newTask(request);
    const bytes = makeBuffer(100_000);
    const name = "résumé 2026 – ñandú.pdf";

    const up = await apiUpload(request, s.ada, t.id, pdf(bytes, name));
    expect(up.status(), await up.text()).toBe(201);
    const att = (await up.json()) as Json;
    expect(att).toMatchObject({ taskId: t.id, fileName: name, contentType: "application/pdf", sizeBytes: bytes.length, uploadedBy: s.ada.userId });
    expect(typeof att.uploaderDisplayName).toBe("string");
    expect(up.headers()["location"]).toContain(`/tasks/${t.id}/attachments/${att.id}/content`);

    const list = await request.get(`${API}/tasks/${t.id}/attachments`, { headers: as(s.grace) });
    expect(list.status()).toBe(200);
    const items = ((await list.json()) as { items: Json[] }).items;
    expect(items.map((i) => i.id)).toEqual([att.id]);
    expect(items[0]).toMatchObject({ fileName: name, sizeBytes: bytes.length, uploaderDisplayName: att.uploaderDisplayName });

    const dl = await request.get(`${API}/tasks/${t.id}/attachments/${att.id}/content`, { headers: as(s.grace) });
    expect(dl.status()).toBe(200);
    expect(Buffer.compare(await dl.body(), bytes)).toBe(0);
    const h = dl.headers();
    expect(h["content-disposition"]).toMatch(/^attachment;/);
    expect(h["content-disposition"]).toContain(`filename*=UTF-8''${encodeURIComponent(name).replace(/[!'()*]/g, (c) => `%${c.charCodeAt(0).toString(16).toUpperCase()}`)}`);
    // The plain fallback name is ASCII only.
    const fallback = /filename="([^"]*)"/.exec(h["content-disposition"] ?? "")?.[1] ?? "";
    expect(fallback).not.toBe("");
    expect(/^[\x20-\x7e]*$/.test(fallback)).toBe(true);
    expect(h["x-content-type-options"]).toBe("nosniff");
    expect(h["content-type"]).toContain("application/pdf");
    expect(h["content-length"]).toBe(String(bytes.length));
  });

  test("list is oldest first and an attachment without a content type is stored as octet-stream", async ({ request }) => {
    const t = await newTask(request);
    const first = await apiUpload(request, s.ada, t.id, { name: "a.bin", buffer: makeBuffer(10, 1) });
    expect(first.status(), await first.text()).toBe(201);
    const second = await apiUpload(request, s.grace, t.id, pdf(makeBuffer(20, 2), "b.pdf"));
    expect(second.status(), await second.text()).toBe(201);
    const items = ((await (await request.get(`${API}/tasks/${t.id}/attachments`, { headers: as(s.ada) })).json()) as { items: Json[] }).items;
    expect(items.map((i) => i.fileName)).toEqual(["a.bin", "b.pdf"]);
    expect(items[0].contentType).toBe("application/octet-stream");
    expect(items[1].uploadedBy).toBe(s.grace.userId);
    // The board card counts them.
    const board = await request.get(`${API}/projects/${project.id}/board`, { headers: as(s.ada) });
    const card = ((await board.json()) as Json).columns.flatMap((c: Json) => c.tasks).find((c: Json) => c.id === t.id);
    expect(card.attachmentCount).toBe(2);
  });

  test("exactly 10 MiB -> 201, 10 MiB + 1 byte -> 413 Tasks.AttachmentTooLarge (through the proxy)", async ({ request }) => {
    const t = await newTask(request);
    const ok = await apiUpload(request, s.ada, t.id, pdf(makeBuffer(MAX_ATTACHMENT_BYTES), "max.bin"));
    expect(ok.status(), await ok.text()).toBe(201);
    expect(((await ok.json()) as Json).sizeBytes).toBe(MAX_ATTACHMENT_BYTES);

    const big = await apiUpload(request, s.ada, t.id, pdf(makeBuffer(MAX_ATTACHMENT_BYTES + 1), "over.bin"));
    await expectProblem(big, 413, "Tasks.AttachmentTooLarge");
    // Nothing was stored for the refused file.
    const items = ((await (await request.get(`${API}/tasks/${t.id}/attachments`, { headers: as(s.ada) })).json()) as { items: Json[] }).items;
    expect(items.map((i) => i.fileName)).toEqual(["max.bin"]);
  });

  test("an empty file -> 400 Tasks.AttachmentInvalid; a body without the file part -> 400", async ({ request }) => {
    const t = await newTask(request);
    const empty = await apiUpload(request, s.ada, t.id, pdf(Buffer.alloc(0), "empty.txt"));
    await expectProblem(empty, 400, "Tasks.AttachmentInvalid");
    const missing = await apiUpload(request, s.ada, t.id, pdf(makeBuffer(10), "x.bin"), "notfile");
    expect(missing.status(), await missing.text()).toBe(400);
    expect(missing.headers()["content-type"]).toContain("application/problem+json");
    const none = await request.post(`${API}/tasks/${t.id}/attachments`, { headers: as(s.ada), multipart: { note: "no file here" } });
    expect(none.status(), await none.text()).toBe(400);
    expect(((await (await request.get(`${API}/tasks/${t.id}/attachments`, { headers: as(s.ada) })).json()) as { items: Json[] }).items).toHaveLength(0);
  });

  test("download of an unknown attachment id -> 404 Tasks.AttachmentNotFound", async ({ request }) => {
    const t = await newTask(request);
    const res = await request.get(`${API}/tasks/${t.id}/attachments/${crypto.randomUUID()}/content`, { headers: as(s.ada) });
    await expectProblem(res, 404, "Tasks.AttachmentNotFound");
  });

  test("a member without access gets 404 on all five operations", async ({ request }) => {
    const t = await newTask(request);
    const mate = await newTask(request, "mate");
    const up = await apiUpload(request, s.ada, t.id, pdf(makeBuffer(50)));
    expect(up.status()).toBe(201);
    const attId = ((await up.json()) as Json).id as string;
    const link = await apiAddLink(request, s.ada, t.id, mate.id);
    expect(link.status(), await link.text()).toBe(201);
    const linkId = ((await link.json()) as Json).id as string;

    const o = s.outsider;
    await expectProblem(await request.get(`${API}/tasks/${t.id}/attachments`, { headers: as(o) }), 404, "Tasks.NotFound");
    await expectProblem(await apiUpload(request, o, t.id, pdf(makeBuffer(50))), 404, "Tasks.NotFound");
    await expectProblem(await request.get(`${API}/tasks/${t.id}/attachments/${attId}/content`, { headers: as(o) }), 404, "Tasks.NotFound");
    await expectProblem(await apiAddLink(request, o, t.id, mate.id), 404, "Tasks.NotFound");
    await expectProblem(await apiRemoveLink(request, o, t.id, linkId, await currentEtag(request, s.ada, t.id)), 404, "Tasks.NotFound");
    // The outsider changed nothing.
    expect(((await (await request.get(`${API}/tasks/${t.id}/attachments`, { headers: as(s.ada) })).json()) as { items: Json[] }).items).toHaveLength(1);
    expect(((await apiGetTask(request, s.ada, t.id)).task.links as Json[]).map((l) => l.id)).toEqual([linkId]);
  });

  test("an archived project answers 409 Projects.Archived on upload and on link (state restored)", async ({ request }) => {
    const a = await newTask(request, "arch-a");
    const b = await newTask(request, "arch-b");
    const arch = await request.post(`${API}/projects/${project.id}/archival`, { headers: as(s.admin) });
    expect(arch.status(), await arch.text()).toBe(200);
    try {
      await expectProblem(await apiUpload(request, s.ada, a.id, pdf(makeBuffer(20))), 409, "Projects.Archived");
      await expectProblem(await apiAddLink(request, s.ada, a.id, b.id), 409, "Projects.Archived");
      // Reads stay open.
      expect((await request.get(`${API}/tasks/${a.id}/attachments`, { headers: as(s.ada) })).status()).toBe(200);
    } finally {
      const un = await request.delete(`${API}/projects/${project.id}/archival`, { headers: as(s.admin) });
      expect(un.status(), await un.text()).toBe(200);
    }
    // Active again: the same writes work.
    expect((await apiUpload(request, s.ada, a.id, pdf(makeBuffer(20)))).status()).toBe(201);
    expect((await apiAddLink(request, s.ada, a.id, b.id)).status()).toBe(201);
  });
});

test.describe("links", () => {
  test("same project: 201 with the target key, GetTask and the board show both directions", async ({ request }) => {
    const src = await newTask(request, "src");
    const dst = await newTask(request, "dst");
    const res = await apiAddLink(request, s.ada, src.id, dst.id, "Blocks");
    expect(res.status(), await res.text()).toBe(201);
    const link = (await res.json()) as Json;
    expect(link).toMatchObject({ targetTaskId: dst.id, linkType: "Blocks", targetKey: dst.key, targetTitle: dst.title, targetStatus: "Backlog" });
    expect(res.headers()["location"]).toContain(`/tasks/${src.id}/links/${link.id}`);

    const source = (await apiGetTask(request, s.ada, src.id)).task;
    expect(source.links).toEqual([link]);
    const target = (await apiGetTask(request, s.grace, dst.id)).task;
    expect(target.links).toEqual([]);
    expect(target.linkedFrom).toEqual([{ id: link.id, sourceTaskId: src.id, sourceKey: src.key, sourceTitle: src.title, sourceStatus: "Backlog", linkType: "Blocks" }]);

    const board = await request.get(`${API}/projects/${project.id}/board`, { headers: as(s.ada) });
    const cards = ((await board.json()) as Json).columns.flatMap((c: Json) => c.tasks) as Json[];
    const srcCard = cards.find((c) => c.id === src.id)!;
    const dstCard = cards.find((c) => c.id === dst.id)!;
    expect([srcCard.linkCount, srcCard.blockedByOpen]).toEqual([1, 0]);
    expect([dstCard.linkCount, dstCard.blockedByOpen]).toEqual([1, 1]);
  });

  test("blockedByOpen counts only incoming Blocks links from tasks that are not Done; the default type is RelatesTo", async ({ request }) => {
    const src = await newTask(request, "src");
    const rel = await newTask(request, "rel");
    const dst = await newTask(request, "dst");
    const plain = await apiAddLink(request, s.ada, rel.id, dst.id);
    expect(plain.status(), await plain.text()).toBe(201);
    expect(((await plain.json()) as Json).linkType).toBe("RelatesTo");
    expect((await apiAddLink(request, s.ada, src.id, dst.id, "Blocks")).status()).toBe(201);

    const cardOf = async (id: string) => {
      const board = await request.get(`${API}/projects/${project.id}/board`, { headers: as(s.ada) });
      return (((await board.json()) as Json).columns.flatMap((c: Json) => c.tasks) as Json[]).find((c) => c.id === id)!;
    };
    expect(await cardOf(dst.id)).toMatchObject({ linkCount: 2, blockedByOpen: 1 });

    // Walk the blocker to Done: it no longer counts as open (links stay).
    let etag = (await apiMove(request, s.ada, src.id, await currentEtag(request, s.ada, src.id), { to: "ToDo", score: 2 })).etag; // AddLink bumped the version
    etag = (await apiAssign(request, s.ada, src.id, etag, s.ada.userId, { workingBranch: "feat/e2e-links" })).etag;
    etag = (await apiMove(request, s.ada, src.id, etag, { to: "Doing" })).etag;
    etag = (await apiMove(request, s.ada, src.id, etag, { to: "Review" })).etag;
    await apiMove(request, s.ada, src.id, etag, { to: "Done" });
    expect(await cardOf(dst.id)).toMatchObject({ linkCount: 2, blockedByOpen: 0 });
    // A link on a Done task can still be added (metadata).
    const late = await newTask(request, "late");
    expect((await apiAddLink(request, s.ada, src.id, late.id, "RelatesTo")).status()).toBe(201);
  });

  test("a target in another project, a non-existent target and a self link are refused with 400", async ({ request }) => {
    const src = await newTask(request, "src");
    const foreign = await newTask(request, "foreign", other.id);
    const foreignRes = await expectProblem(await apiAddLink(request, s.ada, src.id, foreign.id, "Blocks"), 400, "Tasks.LinkTargetInvalid");
    const missingRes = await expectProblem(await apiAddLink(request, s.ada, src.id, crypto.randomUUID(), "Blocks"), 400, "Tasks.LinkTargetInvalid");
    // The two answers are indistinguishable (no enumeration, C7).
    expect({ ...foreignRes, instance: undefined, traceId: undefined }).toEqual({ ...missingRes, instance: undefined, traceId: undefined });
    await expectProblem(await apiAddLink(request, s.ada, src.id, src.id), 400, "Tasks.SelfLink");
    expect((await apiGetTask(request, s.ada, src.id)).task.links).toEqual([]);
  });

  test("a duplicate (same target and type) -> 409 Tasks.DuplicateLink; another type to the same target is fine", async ({ request }) => {
    const src = await newTask(request, "src");
    const dst = await newTask(request, "dst");
    expect((await apiAddLink(request, s.ada, src.id, dst.id, "Blocks")).status()).toBe(201);
    await expectProblem(await apiAddLink(request, s.ada, src.id, dst.id, "Blocks"), 409, "Tasks.DuplicateLink");
    expect((await apiAddLink(request, s.ada, src.id, dst.id, "RelatesTo")).status()).toBe(201);
  });

  test("an unknown link type is a 400 validation problem", async ({ request }) => {
    const src = await newTask(request, "src");
    const dst = await newTask(request, "dst");
    const res = await request.post(`${API}/tasks/${src.id}/links`, { headers: as(s.ada), data: { targetTaskId: dst.id, linkType: "Nonsense" } });
    expect(res.status(), await res.text()).toBe(400);
  });

  test("remove: 204, then 404 Tasks.LinkNotFound; stale If-Match -> 412, missing -> 428", async ({ request }) => {
    const src = await newTask(request, "src");
    const dst = await newTask(request, "dst");
    const link = (await (await apiAddLink(request, s.ada, src.id, dst.id, "DependsOn")).json()) as Json;

    const stale = await currentEtag(request, s.ada, src.id);
    // Any write to the source task makes the earlier ETag stale.
    await apiPatch(request, s.ada, src.id, stale, { title: label("renamed") });
    await expectProblem(await apiRemoveLink(request, s.ada, src.id, link.id, stale), 412, "Concurrency.PreconditionFailed");
    await expectProblem(await apiRemoveLink(request, s.ada, src.id, link.id), 428, "Concurrency.PreconditionRequired");
    // Nothing was removed.
    expect((await apiGetTask(request, s.ada, src.id)).task.links).toHaveLength(1);

    const fresh = await currentEtag(request, s.ada, src.id);
    const del = await apiRemoveLink(request, s.ada, src.id, link.id, fresh);
    expect(del.status(), await del.text()).toBe(204);
    const again = await apiRemoveLink(request, s.ada, src.id, link.id, await currentEtag(request, s.ada, src.id));
    await expectProblem(again, 404, "Tasks.LinkNotFound");
    expect((await apiGetTask(request, s.ada, dst.id)).task.linkedFrom).toEqual([]);
  });
});

test.describe("activity", () => {
  // DECISION: one task walks through every write of 3.1 and 3.4 in a fixed order; the expected types are listed oldest first and compared with
  // the API's newest-first list reversed. "move" is ToDo -> Doing, "promote" is Backlog -> ToDo with a score (MoveTask, ADR 0069). A move inside
  // a column raises nothing (A3) and is asserted to add no entry. Distinctive strings prove that no body, description or reason is copied (A4).
  test("every write produces its entry, newest first, in order, and `data` never holds text content", async ({ request }) => {
    const secret = {
      description: `DESCRIPTION-${sfx()}-zebra`,
      newTitle: `TITLE-${sfx()}-giraffe`,
      reason: `REASON-${sfx()}-walrus`,
      comment: `COMMENT-${sfx()}-lemur`,
      edited: `EDITED-${sfx()}-heron`,
    };
    const created = await apiCreateTask(request, s.ada, project.id, label("activity"), secret.description);
    const id = created.task.id as string;
    const key = created.task.key as string;
    const other1 = await newTask(request, "link-target");

    let etag = (await apiPatch(request, s.ada, id, created.etag, { title: secret.newTitle })).etag; // DetailsEdited
    etag = (await apiMove(request, s.ada, id, etag, { to: "ToDo", score: 5 })).etag; // promote with score
    // A reorder inside the column raises nothing.
    const before = (await apiActivity(request, s.ada, id)).length;
    etag = (await apiPatch(request, s.ada, id, etag, { position: 0.5 })).etag;
    expect((await apiActivity(request, s.ada, id)).length).toBe(before);
    etag = (await apiAssign(request, s.ada, id, etag, s.ada.userId, { workingBranch: "feat/e2e-activity" })).etag; // Assigned
    etag = (await apiAssign(request, s.ada, id, etag, s.grace.userId, { contextNote: "Handing over for review.", workingBranch: "feat/e2e-activity-grace" })).etag; // Reassigned
    etag = (await apiMove(request, s.ada, id, etag, { to: "Doing" })).etag; // move
    etag = (await apiBlock(request, s.ada, id, etag, secret.reason)).etag; // Blocked
    const unblock = await request.post(`${API}/tasks/${id}/unblock`, { headers: as(s.ada, { "If-Match": etag }) });
    expect(unblock.status(), await unblock.text()).toBe(200);
    etag = etagOf(unblock);

    const comment = await request.post(`${API}/tasks/${id}/comments`, { headers: as(s.ada), data: { body: secret.comment } });
    expect(comment.status(), await comment.text()).toBe(201);
    const commentId = ((await comment.json()) as Json).id as string;
    const edit = await request.patch(`${API}/tasks/${id}/comments/${commentId}`, {
      headers: as(s.ada, { "If-Match": await currentEtag(request, s.ada, id), "Content-Type": MERGE_PATCH }),
      data: { body: secret.edited },
    });
    expect(edit.status(), await edit.text()).toBe(200);

    const up = await apiUpload(request, s.ada, id, pdf(makeBuffer(2048), "notes.pdf"));
    expect(up.status(), await up.text()).toBe(201);
    const attachmentId = ((await up.json()) as Json).id as string;
    const link = (await (await apiAddLink(request, s.ada, id, other1.id, "Blocks")).json()) as Json;
    const del = await apiRemoveLink(request, s.ada, id, link.id, await currentEtag(request, s.ada, id));
    expect(del.status()).toBe(204);

    const newestFirst = await apiActivity(request, s.ada, id);
    const types = newestFirst.map((e) => e.type).reverse();
    expect(types).toEqual([
      "TaskCreated",
      "DetailsEdited",
      "StatusChanged",
      "Assigned",
      "Reassigned",
      "StatusChanged",
      "Blocked",
      "Unblocked",
      "CommentAdded",
      "CommentEdited",
      "AttachmentAdded",
      "LinkAdded",
      "LinkRemoved",
    ]);
    // Newest first by time (ties by id descending, which cannot be asserted without equal times).
    const times = newestFirst.map((e) => Date.parse(e.occurredAt));
    expect([...times].sort((x, y) => y - x)).toEqual(times);

    const data = (type: string, nth = 0) => JSON.parse(newestFirst.filter((e) => e.type === type).reverse()[nth].data) as Json;
    expect(data("TaskCreated")).toEqual({ v: 1, key });
    expect(data("DetailsEdited")).toEqual({ v: 1, fields: ["title"] });
    expect(data("StatusChanged", 0)).toEqual({ v: 1, from: "Backlog", to: "ToDo", score: 5 });
    expect(data("StatusChanged", 1)).toEqual({ v: 1, from: "ToDo", to: "Doing" });
    expect(data("Assigned")).toMatchObject({ v: 1, assignee: { kind: "Human", id: s.ada.userId } });
    expect(data("Reassigned")).toMatchObject({ v: 1, from: { kind: "Human", id: s.ada.userId }, to: { kind: "Human", id: s.grace.userId } });
    expect(data("Blocked")).toEqual({ v: 1 });
    expect(data("Unblocked")).toEqual({ v: 1 });
    expect(data("CommentAdded")).toEqual({ v: 1, commentId });
    expect(data("CommentEdited")).toEqual({ v: 1, commentId });
    expect(data("AttachmentAdded")).toEqual({ v: 1, attachmentId, fileName: "notes.pdf", sizeBytes: 2048 });
    expect(data("LinkAdded")).toEqual({ v: 1, linkId: link.id, targetTaskId: other1.id, targetKey: other1.key, linkType: "Blocks" });
    expect(data("LinkRemoved")).toEqual({ v: 1, linkId: link.id, targetTaskId: other1.id, targetKey: other1.key, linkType: "Blocks" });

    for (const e of newestFirst) {
      expect(e.actor.kind).toBe("Human");
      expect(e.tokenUsage).toBeNull();
      expect(typeof e.actorDisplayName).toBe("string");
    }
    expect(newestFirst.every((e) => e.actor.userId === s.ada.userId)).toBe(true);

    // No text content anywhere in the stored data (A4).
    const all = newestFirst.map((e) => e.data).join("\n");
    for (const [what, text] of Object.entries(secret)) expect(all, `${what} must not be copied into activity data`).not.toContain(text);
    // The target task got no entry of its own for the link written on the source.
    expect((await apiActivity(request, s.ada, other1.id)).map((e) => e.type)).toEqual(["TaskCreated"]);
  });

  test("an edit that changes nothing and a description-only edit: no entry / the right field list", async ({ request }) => {
    const t = await newTask(request, "details");
    let etag = (await apiPatch(request, s.ada, t.id, t.etag, { title: t.title })).etag; // identical title: still a successful write
    expect((await apiActivity(request, s.ada, t.id)).map((e) => e.type)).toEqual(["TaskCreated"]);
    etag = (await apiPatch(request, s.ada, t.id, etag, { description: "Something else entirely." })).etag;
    await apiPatch(request, s.ada, t.id, etag, { title: label("both"), description: "And another one." });
    const items = (await apiActivity(request, s.ada, t.id)).filter((e) => e.type === "DetailsEdited").map((e) => JSON.parse(e.data).fields);
    expect(items).toEqual([["title", "description"], ["description"]]);
  });
});

test.describe("attachment removal (F2, C5)", () => {
  async function uploaded(request: APIRequestContext, taskId: string, name = "remove-me.pdf") {
    const up = await apiUpload(request, s.ada, taskId, pdf(makeBuffer(64), name));
    expect(up.status(), await up.text()).toBe(201);
    return ((await up.json()) as Json).id as string;
  }
  const names = async (request: APIRequestContext, taskId: string) =>
    (((await (await request.get(`${API}/tasks/${taskId}/attachments`, { headers: as(s.ada) })).json()) as { items: Json[] }).items).map((i) => i.fileName);

  test("RemoveAttachment 204 then 404", async ({ request }) => {
    const t = await newTask(request);
    const id = await uploaded(request, t.id);
    // Any member with access may remove it, not only the uploader.
    const removed = await apiRemoveAttachment(request, s.grace, t.id, id, await currentEtag(request, s.grace, t.id));
    expect(removed.status(), await removed.text()).toBe(204);
    expect(await names(request, t.id)).toEqual([]);
    await expectProblem(await apiRemoveAttachment(request, s.ada, t.id, id, await currentEtag(request, s.ada, t.id)), 404, "Tasks.AttachmentNotFound");
    expect((await request.get(`${API}/tasks/${t.id}/attachments/${id}/content`, { headers: as(s.ada) })).status()).toBe(404);
  });

  test("RemoveAttachment needs If-Match (428) and fresh version (412)", async ({ request }) => {
    const t = await newTask(request);
    const id = await uploaded(request, t.id);
    const stale = await currentEtag(request, s.ada, t.id);
    await apiPatch(request, s.ada, t.id, stale, { title: label("renamed") });
    await expectProblem(await apiRemoveAttachment(request, s.ada, t.id, id), 428, "Concurrency.PreconditionRequired");
    await expectProblem(await apiRemoveAttachment(request, s.ada, t.id, id, stale), 412, "Concurrency.PreconditionFailed");
    expect(await names(request, t.id)).toEqual(["remove-me.pdf"]);
  });

  test("RemoveAttachment records AttachmentRemoved activity", async ({ request }) => {
    const t = await newTask(request);
    const id = await uploaded(request, t.id, "evidence.pdf");
    expect((await apiRemoveAttachment(request, s.ada, t.id, id, await currentEtag(request, s.ada, t.id))).status()).toBe(204);
    const entries = (await apiActivity(request, s.ada, t.id)).filter((e) => e.type === "AttachmentRemoved");
    expect(entries).toHaveLength(1);
    expect(JSON.parse(entries[0].data)).toMatchObject({ attachmentId: id, fileName: "evidence.pdf" });
    expect(entries[0].actor).toMatchObject({ kind: "Human", userId: s.ada.userId });
  });
});
