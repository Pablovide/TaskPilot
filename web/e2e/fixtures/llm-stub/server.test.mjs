import assert from 'node:assert/strict';
import { once } from 'node:events';
import { after, before, test } from 'node:test';
import { createStubServer } from './server.mjs';

const server = createStubServer();
let base;

before(async () => {
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  base = `http://127.0.0.1:${server.address().port}`;
});

after(async () => {
  server.close();
  await once(server, 'close');
});

async function reset() { await fetch(`${base}/__stub/reset`, { method: 'POST' }); }
async function chat(marker = '', extra = '') {
  const response = await fetch(`${base}/api/chat`, {
    method: 'POST', headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ model: 'test-model', stream: false, messages: [{ role: 'user', content: `${marker}\n${extra}` }] }),
  });
  return { response, body: await response.json() };
}
function output(body) { return JSON.parse(body.message.content); }

const schemas = {
  planner: { type: 'object', properties: { plan: { type: 'string' }, steps: { type: 'array' }, filesToRead: { type: 'array' }, filesToChange: { type: 'array' }, missingContext: { type: ['string', 'null'] } }, required: ['plan', 'steps', 'filesToRead', 'filesToChange', 'missingContext'] },
  architect: { type: 'object', properties: { designNotes: { type: 'string' } }, required: ['designNotes'] },
  implementer: { type: 'object', properties: { edits: { type: 'array' }, notes: { type: 'string' }, missingContext: { type: ['string', 'null'] } }, required: ['edits', 'notes', 'missingContext'] },
  reviewer: { type: 'object', properties: { outcome: { type: 'string' }, findings: { type: 'array' }, rationale: { type: 'string' }, comments: { type: 'array' } }, required: ['outcome', 'findings', 'rationale', 'comments'] },
  tester: { type: 'object', properties: { outcome: { type: 'string' }, testSummary: { type: 'string' } }, required: ['outcome', 'testSummary'] },
};
async function pipelineChat(stage, marker, taskKey = 'TP-12', extras = '') {
  const response = await fetch(`${base}/api/chat`, { method: 'POST', headers: { 'content-type': 'application/json' }, body: JSON.stringify({ model: 'test-model', stream: false, format: { type: 'object', name: 'deliberately-ignored', schema: schemas[stage] }, messages: [{ role: 'user', content: `<section name="task">\nKey: ${taskKey}\nTitle: ${marker}\n</section>\n${extras}` }] }) });
  return { response, body: await response.json() };
}
function sections(...values) { return values.map(([name, value]) => `<section name="${name}">\n${value}\n</section>`).join('\n'); }
async function stageCall(stage, marker, taskKey, sectionList = []) {
  return output((await pipelineChat(stage, marker, taskKey, sections(...sectionList))).body);
}
const pipelineOutput = async (stage, marker, taskKey) => output((await pipelineChat(stage, marker, taskKey)).body);

test('TagsListsModel', async () => {
  const response = await fetch(`${base}/api/tags`);
  assert.equal(response.status, 200);
  const body = await response.json();
  assert.ok(body.models.some((model) => model.name === 'qwen2.5:0.5b'));
});

test('ChatAsk2FirstCallReturnsTwoQuestions', async () => {
  await reset();
  const { response, body } = await chat('[stub:ask2]');
  const result = output(body);
  assert.equal(response.status, 200);
  assert.equal(result.isReady, false);
  assert.equal(result.questions.length, 2);
  assert.ok(result.questions.every((question) => question.length >= 10 && question.length <= 500));
  assert.equal(result.proposedScore, 5);
  assert.ok(result.rationale.length > 0);
});

test('ChatAsk2WithAnswersReturnsReady', async () => {
  // The real prompt shape (analyst.v1, PromptBuilder): a `previous-rounds` section with numbered answers (lead fix, 3.6 phase 5).
  const { body } = await chat('[stub:ask2]', '<section name="previous-rounds">\nRound 1 (Open), proposed score 5\nQuestion 1: Which payment providers must be supported?\nAnswer 1: Stripe and PayPal.\nQuestion 2: Which currencies must the first release support?\nAnswer 2: USD and EUR.\n</section>');
  assert.equal(output(body).isReady, true);
  assert.deepEqual(output(body).questions, []);
  assert.equal(output(body).proposedScore, 5);
});

test('ChatAsk2IgnoresAnswersOutsideThePreviousRoundsSection', async () => {
  // The analyst.v1 few-shot examples in the system text contain "Answer:" lines; they must not count as answers.
  const response = await fetch(`${base}/api/chat`, {
    method: 'POST', headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ model: 'test-model', stream: false, messages: [
      { role: 'system', content: 'Example\nAnswer 1: yes\nAnswer 2: no' },
      { role: 'user', content: '[stub:ask2]\n<section name="previous-rounds">\nNo previous rounds.\n</section>' },
    ] }),
  });
  assert.equal(output(await response.json()).isReady, false);
});

test('ChatReadyReturnsScore5', async () => {
  const { body } = await chat('[stub:ready]');
  assert.equal(output(body).isReady, true);
  assert.equal(output(body).proposedScore, 5);
});

test('ChatGarbageReturnsInvalidJson', async () => {
  const { body } = await chat('[stub:garbage]');
  assert.throws(() => JSON.parse(body.message.content), SyntaxError);
});

test('ChatSlowIsAbortable', async () => {
  await reset();
  const controller = new AbortController();
  const request = fetch(`${base}/api/chat`, {
    method: 'POST', signal: controller.signal, headers: { 'content-type': 'application/json' },
    body: JSON.stringify({ model: 'test-model', stream: false, messages: [{ role: 'user', content: '[stub:slow]' }] }),
  });
  await new Promise((resolve) => setTimeout(resolve, 50));
  controller.abort();
  await assert.rejects(request, { name: 'AbortError' });
  const counts = await (await fetch(`${base}/__stub/calls`)).json();
  assert.equal(counts.slow, 1);
});

test('ChatAsk1ReturnsNewQuestionEachRound', async () => {
  const first = await chat('[stub:ask1]');
  const next = await chat('[stub:ask1]', 'Previous rounds\nRound 1\nQuestion 1: First decision?\nAnswer: First answer.');
  const firstQuestion = output(first.body).questions[0];
  const nextQuestion = output(next.body).questions[0];
  assert.notEqual(firstQuestion, nextQuestion);
  assert.match(nextQuestion, /round 2/i);
});

test('ChatWithoutMarkerReturnsReady3', async () => {
  const { body } = await chat('ordinary task');
  assert.equal(output(body).isReady, true);
  assert.equal(output(body).proposedScore, 3);
});

test('UsageFieldsPresent', async () => {
  const { body } = await chat('[stub:ready]', 'Round 2');
  assert.equal(body.prompt_eval_count, 120);
  assert.equal(body.eval_count, 50);
});

test('UnknownPathIs404', async () => {
  const response = await fetch(`${base}/api/show`, { method: 'POST' });
  assert.equal(response.status, 404);
  assert.equal((await response.json()).error, 'not found');
});

test('CallsCounterAndReset', async () => {
  await reset();
  await chat('[stub:ready]');
  await chat('plain');
  let counts = await (await fetch(`${base}/__stub/calls`)).json();
  assert.equal(counts.ready, 1);
  assert.equal(counts.default, 1);
  await reset();
  counts = await (await fetch(`${base}/__stub/calls`)).json();
  assert.ok(Object.values(counts).every((count) => count === 0));
});

test('pipeline pass: planner, architect, implementer, reviewer, tester outputs match their schemas', async () => {
  for (const stage of Object.keys(schemas)) {
    const result = await pipelineOutput(stage, '[stub:pipeline-full-pass]');
    assert.deepEqual(Object.keys(result).sort(), schemas[stage].required.slice().sort());
  }
  assert.deepEqual((await pipelineOutput('planner', '[stub:pipeline-pass]')).filesToChange, ['README', 'docs/taskpilot-e2e.md']);
  assert.deepEqual((await pipelineOutput('implementer', '[stub:pipeline-pass]')).edits.map((e) => [e.path, e.kind]), [['README', 'modify'], ['docs/taskpilot-e2e.md', 'create']]);
  assert.equal((await pipelineOutput('reviewer', '[stub:pipeline-pass]')).outcome, 'pass');
});

test('pipeline stage is detected from the schema name', async () => {
  assert.equal((await pipelineOutput('planner', '[stub:pipeline-pass]')).steps.length, 2);
  assert.equal((await pipelineOutput('implementer', '[stub:pipeline-pass]')).edits.length, 2);
  assert.equal((await pipelineOutput('reviewer', '[stub:pipeline-pass]')).outcome, 'pass');
  assert.ok((await pipelineOutput('architect', '[stub:pipeline-full-pass]')).designNotes.length > 0);
  assert.equal((await pipelineOutput('tester', '[stub:pipeline-full-pass]')).outcome, 'pass');
});

test('pipeline-full-design follows contract sections through bounce and pass', async () => {
  await reset();
  const marker = '[stub:pipeline-full-design]';
  const order = [];
  const planner = await stageCall('planner', marker, 'TP-FD', [['task', marker], ['instruction', 'Make the requested README and note.']]);
  order.push('planner:plan');
  const design1 = await stageCall('architect', marker, 'TP-FD', [['task', marker], ['instruction', 'Make the requested README and note.'], ['plan', planner.plan], ['files', 'README base content'], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  order.push('architect:designNotes');
  const edit1 = await stageCall('implementer', marker, 'TP-FD', [['task', marker], ['instruction', 'Make the requested README and note.'], ['plan', planner.plan], ['design', design1.designNotes], ['files', 'README base content']]);
  order.push('implementer:edits');
  const diff1 = edit1.edits[0].replace;
  const review1 = await stageCall('reviewer', marker, 'TP-FD', [['task', marker], ['design', design1.designNotes], ['diff', diff1]]);
  order.push(`reviewer:${review1.outcome}`);
  assert.equal(review1.outcome, 'bounce');
  const design2 = await stageCall('architect', marker, 'TP-FD', [['task', marker], ['previous-design', design1.designNotes], ['diff', diff1], ['review-feedback', review1.rationale]]);
  order.push('architect:designNotes');
  assert.notEqual(design2.designNotes, design1.designNotes);
  const edit2 = await stageCall('implementer', marker, 'TP-FD', [['task', marker], ['design', design2.designNotes], ['previous-diff', diff1], ['review-feedback', review1.rationale]]);
  order.push('implementer:edits');
  assert.equal(edit2.edits[0].replace, 'TaskPilot reworked greeting.');
  const falsePositiveReview = await stageCall('reviewer', marker, 'TP-FD', [['task', marker], ['design', 'TaskPilot reworked greeting.'], ['diff', diff1]]);
  assert.equal(falsePositiveReview.outcome, 'bounce', 'design text alone must not satisfy the reviewer');
  const review2 = await stageCall('reviewer', marker, 'TP-FD', [['task', marker], ['design', design2.designNotes], ['diff', edit2.edits[0].replace]]);
  order.push(`reviewer:${review2.outcome}`);
  const tester = await stageCall('tester', marker, 'TP-FD', [['task', marker], ['design', design2.designNotes], ['diff', edit2.edits[0].replace], ['changed-files', 'README now has the reworked greeting.'], ['implementer-notes', edit2.notes], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  order.push(`tester:${tester.outcome}`);
  assert.deepEqual(order, ['planner:plan', 'architect:designNotes', 'implementer:edits', 'reviewer:bounce', 'architect:designNotes', 'implementer:edits', 'reviewer:pass', 'tester:pass']);
});

test('pipeline-full-test-bounce follows contract sections through tester retry', async () => {
  await reset();
  const marker = '[stub:pipeline-full-test-bounce]';
  const order = [];
  const planner = await stageCall('planner', marker, 'TP-FT', [['task', marker], ['instruction', 'Make the requested README and note.']]);
  order.push('planner:plan');
  const design = await stageCall('architect', marker, 'TP-FT', [['task', marker], ['plan', planner.plan], ['files', 'README base content']]);
  order.push('architect:designNotes');
  const edit1 = await stageCall('implementer', marker, 'TP-FT', [['task', marker], ['plan', planner.plan], ['design', design.designNotes], ['files', 'README base content']]);
  order.push('implementer:edits');
  const review1 = await stageCall('reviewer', marker, 'TP-FT', [['task', marker], ['design', design.designNotes], ['diff', edit1.edits[0].replace]]);
  order.push(`reviewer:${review1.outcome}`);
  const tester1 = await stageCall('tester', marker, 'TP-FT', [['task', marker], ['design', design.designNotes], ['diff', edit1.edits[0].replace], ['changed-files', 'README has Hello TaskPilot!'], ['implementer-notes', edit1.notes], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  order.push(`tester:${tester1.outcome}`);
  assert.equal(tester1.outcome, 'bounce');
  const edit2 = await stageCall('implementer', marker, 'TP-FT', [['task', marker], ['design', design.designNotes], ['previous-diff', edit1.edits[0].replace], ['test-feedback', tester1.testSummary]]);
  order.push('implementer:edits');
  assert.equal(edit2.edits[0].replace, 'TaskPilot reworked greeting.');
  const falsePositiveTester = await stageCall('tester', marker, 'TP-FT', [['task', marker], ['design', 'TaskPilot reworked greeting.'], ['diff', edit1.edits[0].replace], ['changed-files', 'No reworked greeting in changed files.'], ['implementer-notes', edit2.notes], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  assert.equal(falsePositiveTester.outcome, 'bounce', 'design text alone must not satisfy the tester');
  const review2 = await stageCall('reviewer', marker, 'TP-FT', [['task', marker], ['design', design.designNotes], ['diff', edit2.edits[0].replace], ['test-feedback', tester1.testSummary]]);
  order.push(`reviewer:${review2.outcome}`);
  const tester2 = await stageCall('tester', marker, 'TP-FT', [['task', marker], ['design', design.designNotes], ['diff', edit2.edits[0].replace], ['changed-files', 'README has the reworked greeting.'], ['implementer-notes', edit2.notes], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  order.push(`tester:${tester2.outcome}`);
  assert.deepEqual(order, ['planner:plan', 'architect:designNotes', 'implementer:edits', 'reviewer:pass', 'tester:bounce', 'implementer:edits', 'reviewer:pass', 'tester:pass']);
});

test('pipeline-full-test-loop always bounces', async () => {
  assert.equal(output((await pipelineChat('tester', '[stub:pipeline-full-test-loop]', 'TP-FL')).body).outcome, 'bounce');
  assert.equal(output((await pipelineChat('tester', '[stub:pipeline-full-test-loop]', 'TP-FL', '<section name="diff">TaskPilot reworked greeting.</section>')).body).outcome, 'bounce');
});

test('pipeline bounce1: first review bounces then passes', async () => {
  await reset();
  assert.equal((await pipelineOutput('reviewer', '[stub:pipeline-bounce1]', 'TP-20')).outcome, 'bounce');
  assert.equal((await pipelineOutput('reviewer', '[stub:pipeline-bounce1]', 'TP-20')).outcome, 'pass');
});

test('pipeline loop: reviewer always bounces', async () => {
  assert.equal((await pipelineOutput('reviewer', '[stub:pipeline-loop]', 'TP-21')).outcome, 'bounce');
  assert.equal((await pipelineOutput('reviewer', '[stub:pipeline-loop]', 'TP-21')).outcome, 'bounce');
});

test('pipeline missing: planner asks a question', async () => {
  assert.equal((await pipelineOutput('planner', '[stub:pipeline-missing]')).missingContext, 'Which file holds the greeting text?');
});

test('pipeline bad-edit: implementer search text not in README', async () => {
  assert.notEqual((await pipelineOutput('implementer', '[stub:pipeline-bad-edit]')).edits[0].search, 'Hello World!');
});

test('pipeline-retry-pass: first run implementer returns a search not in README on every attempt', async () => {
  await reset();
  await pipelineChat('planner', '[stub:pipeline-retry-pass]', 'TP-902');
  for (let attempt = 0; attempt < 3; attempt++) {
    // A retry is still the same run: only the planner starts a new run.
    const result = output((await pipelineChat('implementer', '[stub:pipeline-retry-pass]', 'TP-902')).body);
    assert.notEqual(result.edits[0].search, 'Hello World!');
  }
});

test('pipeline-retry-pass: second run (new planner call) returns the passing script', async () => {
  await pipelineChat('planner', '[stub:pipeline-retry-pass]', 'TP-903');
  await pipelineChat('implementer', '[stub:pipeline-retry-pass]', 'TP-903');
  await pipelineChat('planner', '[stub:pipeline-retry-pass]', 'TP-903');
  const result = output((await pipelineChat('implementer', '[stub:pipeline-retry-pass]', 'TP-903')).body);
  assert.equal(result.edits[0].search, 'Hello World!');
});

test('pipeline-retry-pass: state is per task', async () => {
  await reset();
  await pipelineChat('planner', '[stub:pipeline-retry-pass]', 'TP-904');
  await pipelineChat('implementer', '[stub:pipeline-retry-pass]', 'TP-904');
  await pipelineChat('planner', '[stub:pipeline-retry-pass]', 'TP-905');
  const result = output((await pipelineChat('implementer', '[stub:pipeline-retry-pass]', 'TP-905')).body);
  assert.notEqual(result.edits[0].search, 'Hello World!');
});

test('analyst-late: response delayed by STUB_ANALYST_LATE_MS', async () => {
  const prior = process.env.STUB_ANALYST_LATE_MS;
  process.env.STUB_ANALYST_LATE_MS = '60';
  try {
    const start = Date.now();
    const { response, body } = await chat('[stub:analyst-late]');
    assert.equal(response.status, 200);
    assert.ok(Date.now() - start >= 50);
    assert.equal(output(body).isReady, true);
  } finally {
    if (prior === undefined) delete process.env.STUB_ANALYST_LATE_MS;
    else process.env.STUB_ANALYST_LATE_MS = prior;
  }
});

test('pipeline-whole-file: implementer returns one replaceFile edit with full README content', async () => {
  const result = output((await pipelineChat('implementer', '[stub:pipeline-whole-file]', 'TP-WHOLE')).body);
  assert.equal(result.edits.length, 1);
  assert.deepEqual(result.edits[0], { path: 'README', kind: 'replaceFile', search: null, replace: null, content: '# TaskPilot\n\nHello TaskPilot!\n\nTaskPilot end-to-end fixture note.\n' });
});

test('existing scenarios unchanged', async () => {
  assert.equal(output((await chat('[stub:ready]')).body).isReady, true);
  assert.equal(output((await pipelineChat('reviewer', '[stub:pipeline-bounce1]', 'TP-EXISTING')).body).outcome, 'bounce');
});

test('pipeline slow: responses delayed', async () => {
  const start = Date.now();
  const { response } = await pipelineChat('planner', '[stub:pipeline-slow]', 'TP-SLOW');
  assert.equal(response.status, 200);
  assert.ok(Date.now() - start >= 7900);
});

test('memory hash endpoint returns the hash of the last memory section', async () => {
  await pipelineChat('planner', '[stub:pipeline-pass]', 'TP-900', '<section name="memory">\nremember this\n</section>');
  const result = await (await fetch(`${base}/__stub/last-memory-hash?taskKey=TP-900`)).json();
  const { createHash } = await import('node:crypto');
  assert.equal(result.hash, createHash('sha256').update('remember this').digest('hex').slice(0, 16));
});

test('memory hash is null without memory', async () => {
  await pipelineChat('planner', '[stub:pipeline-pass]', 'TP-901');
  assert.equal((await (await fetch(`${base}/__stub/last-memory-hash?taskKey=TP-901`)).json()).hash, null);
});

test('analyst scripts unchanged', async () => {
  const { body } = await chat('[stub:ask1]');
  assert.equal(output(body).isReady, false);
  assert.match(output(body).questions[0], /refinement round/i);
});

test('unknown marker falls back to pass', async () => {
  assert.equal((await pipelineOutput('reviewer', '[stub:unknown]')).outcome, 'pass');
});

test('pipeline enum values use the schema camelCase names (3.8 D1)', async () => {
  const kinds = (await pipelineOutput('implementer', '[stub:pipeline-pass]')).edits.map((e) => e.kind);
  for (const kind of kinds) assert.ok(['modify', 'create', 'delete'].includes(kind), kind);
  const review = await pipelineOutput('reviewer', '[stub:pipeline-loop]', 'TP-D1');
  assert.ok(['pass', 'bounce', 'blocked'].includes(review.outcome), review.outcome);
  for (const finding of review.findings) assert.ok(['design', 'pattern', 'other'].includes(finding), finding);
});

test('pipeline-delivery: the second run changes the greeting of the first', async () => {
  const first = await stageCall('implementer', '[stub:pipeline-delivery]', 'TP-D2', [['files', '1| Hello World!']]);
  assert.deepEqual(first.edits.map((edit) => [edit.path, edit.kind]), [['README', 'modify'], ['docs/taskpilot-e2e.md', 'create']]);
  const second = await stageCall('implementer', '[stub:pipeline-delivery]', 'TP-D2', [['files', '1| Hello TaskPilot!']]);
  assert.deepEqual(second.edits.map((edit) => [edit.path, edit.replace]), [['README', 'Hello again, TaskPilot!']]);
});

test('pipeline-hostile: the plan has text that a Git host acts on; pipeline-ci-file edits a workflow', async () => {
  const { plan } = await pipelineOutput('planner', '[stub:pipeline-hostile]');
  for (const text of ['\n/approve\n', '@octocat', 'fixes #1', '<!--', '![tracker]']) assert.ok(plan.includes(text), text);
  assert.equal((await pipelineOutput('implementer', '[stub:pipeline-ci-file]')).edits[0].path, '.github/workflows/build.yml');
});
