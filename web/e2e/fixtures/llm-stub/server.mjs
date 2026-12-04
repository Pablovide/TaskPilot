import http from 'node:http';
import { createHash } from 'node:crypto';

const MODEL = process.env.LLM_STUB_MODEL ?? 'qwen2.5:0.5b';
const SCENARIOS = ['ask2', 'ready', 'garbage', 'slow', 'ask1', 'maxrounds'];
const PIPELINE_SCENARIOS = ['pipeline-pass', 'pipeline-bounce1', 'pipeline-loop', 'pipeline-missing', 'pipeline-bad-edit', 'pipeline-slow'];

function sendJson(response, status, value) {
  response.writeHead(status, { 'content-type': 'application/json; charset=utf-8' });
  response.end(JSON.stringify(value));
}

async function readJson(request) {
  const chunks = [];
  for await (const chunk of request) chunks.push(chunk);
  return JSON.parse(Buffer.concat(chunks).toString('utf8'));
}

function scenarioFor(messages) {
  const text = (Array.isArray(messages) ? messages : []).map((message) => String(message?.content ?? '')).join('\n');
  return SCENARIOS.find((scenario) => text.includes(`[stub:${scenario}]`)) ?? 'default';
}

function messageText(messages) { return (Array.isArray(messages) ? messages : []).map((m) => String(m?.content ?? '')).join('\n'); }
function schemaStage(format) {
  const properties = format?.schema?.properties ?? format?.properties ?? {};
  if ('steps' in properties) return 'planner';
  if ('edits' in properties) return 'implementer';
  if ('comments' in properties) return 'reviewer';
  return null;
}
function taskDetails(messages) {
  const text = messageText(messages);
  const section = text.match(/<section name="task">([\s\S]*?)<\/section>/i)?.[1] ?? text;
  const key = section.match(/\b(?:task\s*key|key)\s*[:=]\s*([A-Z]+-\d+)\b/i)?.[1]
    ?? section.match(/\b([A-Z]{2,}-\d+)\b/)?.[1] ?? 'unknown';
  return { section, key, title: section.match(/^\s*title\s*:\s*(.*)$/im)?.[1] ?? section };
}
function memoryContent(messages) {
  const match = messageText(messages).match(/<section name="memory">([\s\S]*?)<\/section>/i);
  return match?.[1]?.trim() ?? '';
}
function pipelineScenario(title) { return PIPELINE_SCENARIOS.find((s) => title.includes(`[stub:${s}]`)) ?? 'pipeline-pass'; }
function pipelineOutput(stage, scenario, bounceCount) {
  if (stage === 'planner') return {
    plan: 'Update the greeting and add the TaskPilot E2E note.',
    steps: ['Update README greeting', 'Create the E2E note'], filesToRead: ['README'],
    filesToChange: ['README', 'docs/taskpilot-e2e.md'],
    missingContext: scenario === 'pipeline-missing' ? 'Which file holds the greeting text?' : null,
  };
  if (stage === 'implementer') return {
    edits: [
      { path: 'README', kind: 'Modify', search: scenario === 'pipeline-bad-edit' ? 'This text is not in README.' : 'Hello World!', replace: 'Hello TaskPilot!', content: null },
      { path: 'docs/taskpilot-e2e.md', kind: 'Create', search: null, replace: null, content: 'TaskPilot end-to-end fixture note.' },
    ], notes: 'Applied the requested greeting update.', missingContext: null,
  };
  const bounce = scenario === 'pipeline-loop' || (scenario === 'pipeline-bounce1' && bounceCount === 0);
  return { outcome: bounce ? 'Bounce' : 'Pass', findings: bounce ? ['Correctness'] : [], rationale: bounce ? 'Please adjust the proposed change.' : 'The changes match the task and are reviewable.', comments: [{ path: 'README', note: 'Greeting update is clear.' }] };
}

function roundsIn(messages) {
  const text = (Array.isArray(messages) ? messages : []).map((message) => String(message?.content ?? '')).join('\n');
  const found = [...text.matchAll(/\bround\s+(\d+)\b/gi)].map((match) => Number(match[1]));
  return found.length ? Math.max(...found) : 0;
}

function hasTwoAnswers(messages) {
  // Lead fix (3.6 phase 5, WS5b defect): read only the user messages' `previous-rounds` section, never the system text (the
  // analyst.v1 few-shot examples contain "Answer:" lines), and count answered entries only.
  const user = (Array.isArray(messages) ? messages : [])
    .filter((message) => message?.role === 'user')
    .map((message) => String(message?.content ?? ''))
    .join('\n');
  const match = user.match(/<section name="previous-rounds">([\s\S]*?)<\/section>/);
  if (!match) return false;
  const answered = [...match[1].matchAll(/^Answer \d+: (.*)$/gm)].filter((m) => m[1].trim() !== '(not answered)');
  return answered.length >= 2;
}

function analystOutput(scenario, messages) {
  const round = roundsIn(messages);
  if (scenario === 'ask2' && !hasTwoAnswers(messages)) {
    return { questions: ['Which payment providers must be supported?', 'Which currencies must the first release support?'], proposedScore: 5, isReady: false, rationale: 'The payment scope needs two product decisions before the work can be estimated.' };
  }
  if (scenario === 'ask1' || scenario === 'maxrounds') {
    const number = Math.max(1, round + 1);
    return { questions: [`Which acceptance detail should be fixed for refinement round ${number}?`], proposedScore: 5, isReady: false, rationale: `One new decision remains for refinement round ${number}.` };
  }
  const score = scenario === 'default' ? 3 : 5;
  return { questions: [], proposedScore: score, isReady: true, rationale: 'The goal is clear, the acceptance criteria are inferable, and the work is estimable.' };
}

export function createStubServer() {
  const counts = Object.fromEntries([...SCENARIOS, 'default'].map((scenario) => [scenario, 0]));
  const pipelineCounts = Object.fromEntries(PIPELINE_SCENARIOS.map((scenario) => [scenario, 0]));
  const bounceCounts = new Map();
  const memories = new Map();
  const server = http.createServer(async (request, response) => {
    const url = new URL(request.url ?? '/', 'http://localhost');
    if (request.method === 'GET' && url.pathname === '/api/tags') {
      sendJson(response, 200, { models: [{ name: MODEL, model: MODEL, modified_at: '2026-01-01T00:00:00Z', size: 1, digest: 'stub', details: { format: 'stub', family: 'stub', families: ['stub'], parameter_size: '0', quantization_level: 'stub' } }] });
      return;
    }
    if (request.method === 'GET' && url.pathname === '/__stub/calls') {
      sendJson(response, 200, { ...counts, ...pipelineCounts });
      return;
    }
    if (request.method === 'GET' && url.pathname === '/__stub/last-memory-hash') {
      const content = memories.get(url.searchParams.get('taskKey') ?? '') ?? '';
      sendJson(response, 200, { hash: content ? createHash('sha256').update(content, 'utf8').digest('hex').slice(0, 16) : null });
      return;
    }
    if (request.method === 'POST' && url.pathname === '/__stub/reset') {
      for (const key of Object.keys(counts)) counts[key] = 0;
      for (const key of Object.keys(pipelineCounts)) pipelineCounts[key] = 0;
      bounceCounts.clear(); memories.clear();
      sendJson(response, 200, { reset: true });
      return;
    }
    if (request.method === 'POST' && url.pathname === '/api/chat') {
      let payload;
      try { payload = await readJson(request); } catch { sendJson(response, 400, { error: 'invalid JSON' }); return; }
      if (payload.stream === true) {
        sendJson(response, 404, { error: 'not found' });
        return;
      }
      const stage = schemaStage(payload.format);
      if (stage) {
        const { key, title } = taskDetails(payload.messages);
        const scenario = pipelineScenario(title);
        pipelineCounts[scenario]++;
        memories.set(key, memoryContent(payload.messages));
        const callCount = bounceCounts.get(key) ?? 0;
        bounceCounts.set(key, callCount + (stage === 'reviewer' ? 1 : 0));
        const respond = () => {
          if (response.destroyed) return;
          const content = JSON.stringify(pipelineOutput(stage, scenario, callCount));
          sendJson(response, 200, { model: payload.model ?? MODEL, created_at: new Date(0).toISOString(), message: { role: 'assistant', content }, done: true, prompt_eval_count: 100, eval_count: 50 });
        };
        if (scenario === 'pipeline-slow') {
          const delay = Math.max(0, Number.parseInt(process.env.STUB_SLOW_MS ?? '8000', 10) || 0);
          const timer = setTimeout(respond, delay);
          response.on('close', () => clearTimeout(timer));
        } else respond();
        console.log(`scenario=${scenario} stage=${stage} status=${scenario === 'pipeline-slow' ? 'delayed' : 200}`);
        return;
      }
      const scenario = scenarioFor(payload.messages);
      counts[scenario]++;
      if (scenario === 'slow') {
        const timer = setTimeout(() => {
          if (!response.destroyed) {
            const content = JSON.stringify(analystOutput('ready', payload.messages));
            sendJson(response, 200, { model: payload.model ?? MODEL, created_at: new Date(0).toISOString(), message: { role: 'assistant', content }, done: true, prompt_eval_count: 100 + roundsIn(payload.messages) * 10, eval_count: 50 });
          }
        }, 20_000);
        response.on('close', () => clearTimeout(timer));
        console.log(`scenario=${scenario} status=delayed`);
        return;
      }
      if (scenario === 'garbage') {
        sendJson(response, 200, { model: payload.model ?? MODEL, created_at: new Date(0).toISOString(), message: { role: 'assistant', content: 'this is not valid JSON' }, done: true, prompt_eval_count: 100 + roundsIn(payload.messages) * 10, eval_count: 50 });
        console.log(`scenario=${scenario} status=200`);
        return;
      }
      const content = JSON.stringify(analystOutput(scenario, payload.messages));
      sendJson(response, 200, { model: payload.model ?? MODEL, created_at: new Date(0).toISOString(), message: { role: 'assistant', content }, done: true, prompt_eval_count: 100 + roundsIn(payload.messages) * 10, eval_count: 50 });
      console.log(`scenario=${scenario} status=200`);
      return;
    }
    sendJson(response, 404, { error: 'not found' });
  });
  return server;
}

if (process.argv[1] && import.meta.url === new URL(`file://${process.argv[1]}`).href) {
  const server = createStubServer();
  server.listen(11434, '0.0.0.0', () => console.log('LLM stub listening on 11434'));
}
