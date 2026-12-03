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
