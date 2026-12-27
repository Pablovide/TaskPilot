import assert from 'node:assert/strict';
import { spawn } from 'node:child_process';
import { once } from 'node:events';
import { after, before, test } from 'node:test';
import { fileURLToPath } from 'node:url';
import { createStubServer } from '../llm-stub/server.mjs';

const CLI = fileURLToPath(new URL('./cli.mjs', import.meta.url));
const server = createStubServer();
let stubUrl;

before(async () => {
  server.listen(0, '127.0.0.1');
  await once(server, 'listening');
  stubUrl = `http://127.0.0.1:${server.address().port}`;
});

after(() => {
  server.close();
  server.closeAllConnections();
});

const object = (...names) => ({ type: 'object', properties: Object.fromEntries(names.map((name) => [name, {}])) });
const SCHEMAS = {
  analyst: object('questions', 'proposedScore', 'isReady', 'rationale'),
  planner: object('plan', 'steps', 'filesToRead', 'filesToChange', 'missingContext'),
  architect: object('designNotes'),
  implementer: object('edits', 'notes', 'missingContext'),
  reviewer: object('outcome', 'findings', 'rationale', 'comments'),
  tester: object('outcome', 'testSummary'),
  probe: object('ok'),
};
const OAUTH = { CLAUDE_CODE_OAUTH_TOKEN: 'fake-token' };

function args({ schema = SCHEMAS.analyst, model = 'haiku', tools = '', extra = [] } = {}) {
  return ['-p', '--output-format', 'json', '--json-schema', JSON.stringify(schema), '--model', model, '--system-prompt', 'system',
    '--tools', tools, '--disallowedTools', 'mcp__*', '--strict-mcp-config', '--permission-mode', 'dontAsk',
    '--no-session-persistence', '--max-turns', '3', '--setting-sources', '',
    '--settings', '{"permissions":{"deny":["Read(//**)","Read(~/**)"]}}', ...extra];
}

function start(argv, env) {
  return spawn(process.execPath, [CLI, ...argv], { env: { FAKE_CLAUDE_STUB_URL: stubUrl, CLAUDE_CODE_DISABLE_ATTACHMENTS: '1', ...env } });
}

async function run(argv, { stdin = '', env = OAUTH } = {}) {
  const child = start(argv, env);
  let stdout = '';
  let stderr = '';
  child.stdout.on('data', (chunk) => { stdout += chunk; });
  child.stderr.on('data', (chunk) => { stderr += chunk; });
  child.stdin.on('error', () => {});
  child.stdin.end(stdin);
  const [code] = await once(child, 'close');
  return { code, stdout, stderr, json: () => JSON.parse(stdout) };
}

const task = (marker, key) => `<<<USER>>>\n<section name="task">\nKey: ${key}\nTitle: ${marker}\n</section>\n\nAnswer with the JSON object only.`;
const sections = (...values) => values.map(([name, value]) => `<section name="${name}">\n${value}\n</section>`).join('\n');
const stagePrompt = (marker, key, values = []) => `${task(marker, key)}\n${sections(...values)}`;

test('version prints pinned version', async () => {
  const done = await run(['--version'], { env: {} });
  assert.equal(done.code, 0);
  assert.equal(done.stdout.trim(), '2.1.339 (Claude Code)');
});

test('unknown flag exits 1', async () => {
  const done = await run(args({ extra: ['--resume'] }));
  assert.equal(done.code, 1);
  assert.match(done.stderr, /error: unknown option '--resume'/);
});

test('tools enabled is refused', async () => {
  const done = await run(args({ tools: 'Bash' }));
  assert.equal(done.code, 2);
  assert.match(done.stderr, /--tools/);
  assert.equal(done.stdout, '');
});

test('attachments enabled is refused', async () => {
  const done = await run(args(), { env: { ...OAUTH, CLAUDE_CODE_DISABLE_ATTACHMENTS: '' } });
  assert.equal(done.code, 2);
  assert.match(done.stderr, /CLAUDE_CODE_DISABLE_ATTACHMENTS/);
});

test('settings and session isolation missing is refused', async () => {
  const without = (flag, withValue) => {
    const argv = args();
    const i = argv.indexOf(flag);
    argv.splice(i, withValue ? 2 : 1);
    return argv;
  };
  for (const argv of [without('--settings', true), without('--setting-sources', true), without('--no-session-persistence', false),
    args().map((value) => (value === 'dontAsk' ? 'default' : value))]) {
    assert.equal((await run(argv)).code, 2);
  }
});

test('mcp isolation missing is refused', async () => {
  const withoutStrict = await run(args().filter((value) => value !== '--strict-mcp-config'));
  assert.equal(withoutStrict.code, 2);
  const widened = await run(args().map((value) => (value === 'mcp__*' ? 'Bash' : value)));
  assert.equal(widened.code, 2);
});

test('missing credential is refused', async () => {
  const done = await run(args(), { env: {} });
  assert.equal(done.code, 2);
  assert.match(done.stderr, /credential/);
});

test('both credentials are refused', async () => {
  const done = await run(args(), { env: { ...OAUTH, ANTHROPIC_API_KEY: 'fake-key' } });
  assert.equal(done.code, 2);
  assert.doesNotMatch(done.stderr, /fake-key|fake-token/);
});

test('bare with oauth is refused', async () => {
  assert.equal((await run(args({ extra: ['--bare'] }))).code, 2);
  const apiKey = await run(args({ schema: SCHEMAS.probe, extra: ['--bare'] }), { env: { ANTHROPIC_API_KEY: 'fake-key' } });
  assert.equal(apiKey.code, 0);
  assert.deepEqual(apiKey.json().structured_output, { ok: true });
});

test('ask2 answers analyst questions in cli shape', async () => {
  const first = await run(args(), { stdin: '<<<USER>>>\n[stub:ask2]\n\nAnswer with the JSON object only.' });
  assert.equal(first.code, 0);
  const body = first.json();
  assert.equal(body.type, 'result');
  assert.equal(body.is_error, false);
  assert.equal(body.structured_output.questions.length, 2);
  assert.deepEqual(JSON.parse(body.result), body.structured_output);

  const answered = '<<<USER>>>\n[stub:ask2]\n<section name="previous-rounds">\nAnswer 1: Stripe\nAnswer 2: EUR\n</section>';
  assert.equal((await run(args(), { stdin: answered })).json().structured_output.isReady, true);
});

test('in process stub answers without a stub service', async () => {
  const done = await run(args(), { stdin: '[stub:ready]', env: { ...OAUTH, FAKE_CLAUDE_STUB_URL: 'inprocess' } });
  assert.equal(done.code, 0);
  assert.equal(done.json().structured_output.isReady, true);
});

test('pipeline-pass answers planner implementer and reviewer', async () => {
  const answers = {};
  for (const stage of ['planner', 'implementer', 'reviewer']) {
    const done = await run(args({ schema: SCHEMAS[stage] }), { stdin: task('[stub:pipeline-pass]', 'TP-1') });
    assert.equal(done.code, 0);
    answers[stage] = done.json().structured_output;
  }
  assert.ok(answers.planner.steps.length > 0);
  assert.ok(answers.implementer.edits.length > 0);
  assert.equal(answers.reviewer.outcome, 'pass');
});

test('pipeline full stage detection returns architect and tester shapes before reviewer matching', async () => {
  const design = await run(args({ schema: SCHEMAS.architect }), { stdin: task('[stub:pipeline-full-pass]', 'TP-FULL') });
  assert.equal(design.code, 0);
  assert.ok(design.json().structured_output.designNotes.length > 0);
  const validation = await run(args({ schema: SCHEMAS.tester }), { stdin: task('[stub:pipeline-full-pass]', 'TP-FULL') });
  assert.equal(validation.code, 0);
  assert.deepEqual(Object.keys(validation.json().structured_output).sort(), ['outcome', 'testSummary']);
  assert.equal(validation.json().structured_output.outcome, 'pass');
});

test('pipeline-full-design follows contract sections through bounce and pass', async () => {
  const marker = '[stub:pipeline-full-design]';
  const order = [];
  const call = async (stage, values) => (await run(args({ schema: SCHEMAS[stage] }), { stdin: stagePrompt(marker, 'TP-FDES', values) })).json().structured_output;
  const planner = await call('planner', [['instruction', 'Make the requested README and note.']]);
  order.push('planner:plan');
  const design1 = await call('architect', [['instruction', 'Make the requested README and note.'], ['plan', planner.plan], ['files', 'README base content'], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  order.push('architect:designNotes');
  const edit1 = await call('implementer', [['plan', planner.plan], ['design', design1.designNotes], ['files', 'README base content']]);
  order.push('implementer:edits');
  const review1 = await call('reviewer', [['design', design1.designNotes], ['diff', edit1.edits[0].replace]]);
  order.push(`reviewer:${review1.outcome}`);
  assert.equal(review1.outcome, 'bounce');
  const design2 = await call('architect', [['previous-design', design1.designNotes], ['diff', edit1.edits[0].replace], ['review-feedback', review1.rationale]]);
  order.push('architect:designNotes');
  assert.notEqual(design2.designNotes, design1.designNotes);
  const edit2 = await call('implementer', [['design', design2.designNotes], ['previous-diff', edit1.edits[0].replace], ['review-feedback', review1.rationale]]);
  order.push('implementer:edits');
  assert.equal(edit2.edits[0].replace, 'TaskPilot reworked greeting.');
  assert.equal((await call('reviewer', [['design', 'TaskPilot reworked greeting.'], ['diff', edit1.edits[0].replace]])).outcome, 'bounce');
  const review2 = await call('reviewer', [['design', design2.designNotes], ['diff', edit2.edits[0].replace]]);
  order.push(`reviewer:${review2.outcome}`);
  const tester = await call('tester', [['design', design2.designNotes], ['diff', edit2.edits[0].replace], ['changed-files', 'README has the reworked greeting.'], ['implementer-notes', edit2.notes], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  order.push(`tester:${tester.outcome}`);
  assert.deepEqual(order, ['planner:plan', 'architect:designNotes', 'implementer:edits', 'reviewer:bounce', 'architect:designNotes', 'implementer:edits', 'reviewer:pass', 'tester:pass']);
});

test('pipeline-full-test-bounce follows contract sections through tester retry', async () => {
  const marker = '[stub:pipeline-full-test-bounce]';
  const order = [];
  const call = async (stage, values) => (await run(args({ schema: SCHEMAS[stage] }), { stdin: stagePrompt(marker, 'TP-FTB', values) })).json().structured_output;
  const planner = await call('planner', [['instruction', 'Make the requested README and note.']]);
  order.push('planner:plan');
  const design = await call('architect', [['plan', planner.plan], ['files', 'README base content']]);
  order.push('architect:designNotes');
  const edit1 = await call('implementer', [['plan', planner.plan], ['design', design.designNotes], ['files', 'README base content']]);
  order.push('implementer:edits');
  const review1 = await call('reviewer', [['design', design.designNotes], ['diff', edit1.edits[0].replace]]);
  order.push(`reviewer:${review1.outcome}`);
  const tester1 = await call('tester', [['design', design.designNotes], ['diff', edit1.edits[0].replace], ['changed-files', 'README has Hello TaskPilot!'], ['implementer-notes', edit1.notes], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  order.push(`tester:${tester1.outcome}`);
  assert.equal(tester1.outcome, 'bounce');
  const edit2 = await call('implementer', [['design', design.designNotes], ['previous-diff', edit1.edits[0].replace], ['test-feedback', tester1.testSummary]]);
  order.push('implementer:edits');
  assert.equal(edit2.edits[0].replace, 'TaskPilot reworked greeting.');
  assert.equal((await call('tester', [['design', 'TaskPilot reworked greeting.'], ['diff', edit1.edits[0].replace], ['changed-files', 'No reworked greeting here.'], ['implementer-notes', edit2.notes], ['repository-context', 'README is public project documentation.'], ['memory', '']])).outcome, 'bounce');
  const review2 = await call('reviewer', [['design', design.designNotes], ['diff', edit2.edits[0].replace], ['test-feedback', tester1.testSummary]]);
  order.push(`reviewer:${review2.outcome}`);
  const tester2 = await call('tester', [['design', design.designNotes], ['diff', edit2.edits[0].replace], ['changed-files', 'README has the reworked greeting.'], ['implementer-notes', edit2.notes], ['repository-context', 'README is public project documentation.'], ['memory', '']]);
  order.push(`tester:${tester2.outcome}`);
  assert.deepEqual(order, ['planner:plan', 'architect:designNotes', 'implementer:edits', 'reviewer:pass', 'tester:bounce', 'implementer:edits', 'reviewer:pass', 'tester:pass']);
});

test('pipeline-full-test-loop always bounces', async () => {
  for (const prompt of [task('[stub:pipeline-full-test-loop]', 'TP-FTL'), `${task('[stub:pipeline-full-test-loop]', 'TP-FTL')}\n<section name="diff">TaskPilot reworked greeting.</section>`]) {
    assert.equal((await run(args({ schema: SCHEMAS.tester }), { stdin: prompt })).json().structured_output.outcome, 'bounce');
  }
});

test('pipeline-bounce1 bounces once across processes', async () => {
  const outcomes = [];
  for (let i = 0; i < 2; i++) {
    const done = await run(args({ schema: SCHEMAS.reviewer }), { stdin: task('[stub:pipeline-bounce1]', 'TP-2') });
    outcomes.push(done.json().structured_output.outcome);
  }
  assert.deepEqual(outcomes, ['bounce', 'pass']);
});

test('garbage answers invalid structured output', async () => {
  const done = await run(args(), { stdin: '[stub:garbage]' });
  assert.equal(done.code, 0);
  assert.equal(done.json().structured_output, undefined);
  assert.throws(() => JSON.parse(done.json().result));
});

test('cc-auth exits 1 with authentication error', async () => {
  for (const options of [{ stdin: '[stub:cc-auth]' }, { model: '[stub:cc-auth]' }]) {
    const done = await run(args({ schema: SCHEMAS.probe, model: options.model }), options);
    assert.equal(done.code, 1);
    assert.equal(done.json().is_error, true);
    assert.equal(done.json().api_error, 'authentication_failed');
  }
});

test('cc-budget reports budget error', async () => {
  const done = await run(args({ extra: ['--max-budget-usd', '0.25'] }), { stdin: '[stub:cc-budget]' });
  const body = done.json();
  assert.equal(done.code, 1);
  assert.equal(body.is_error, true);
  assert.equal(body.subtype, 'error_max_budget_usd');
  assert.match(body.result, /budget/i);
  assert.equal(body.total_cost_usd, 0.25);
});

test('cc-slow stops on sigterm', { timeout: 10_000 }, async () => {
  const child = start(args(), OAUTH);
  child.stdin.end('[stub:cc-slow]');
  await new Promise((resolve) => setTimeout(resolve, 1000));
  assert.equal(child.exitCode, null);
  child.kill('SIGTERM');
  const [code, signal] = await once(child, 'close');
  // Windows has no signals: the process is terminated and reports the signal name instead of running the handler.
  assert.ok(code === 143 || signal === 'SIGTERM');
});

test('usage and cost are present', async () => {
  const body = (await run(args({ model: 'sonnet' }), { stdin: '[stub:ready]' })).json();
  assert.equal(body.usage.input_tokens, 100);
  assert.equal(body.usage.output_tokens, 50);
  assert.equal(body.modelUsage.sonnet.inputTokens, 100);
  assert.ok(body.total_cost_usd > 0);
  assert.equal(body.modelUsage.sonnet.costUSD, body.total_cost_usd);
});
