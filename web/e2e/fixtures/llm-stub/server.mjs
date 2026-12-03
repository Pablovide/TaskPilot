import http from 'node:http';

const MODEL = process.env.LLM_STUB_MODEL ?? 'qwen2.5:0.5b';
const SCENARIOS = ['ask2', 'ready', 'garbage', 'slow', 'ask1', 'maxrounds'];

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

function roundsIn(messages) {
  const text = (Array.isArray(messages) ? messages : []).map((message) => String(message?.content ?? '')).join('\n');
  const found = [...text.matchAll(/\bround\s+(\d+)\b/gi)].map((match) => Number(match[1]));
  return found.length ? Math.max(...found) : 0;
}

function hasTwoAnswers(messages) {
  const text = (Array.isArray(messages) ? messages : []).map((message) => String(message?.content ?? '')).join('\n');
  const roundSection = text.split(/previous rounds|rounds section|refinement rounds/i).slice(1).join('\n');
  const answerCount = [...roundSection.matchAll(/\banswer(?:\s+\d+)?\s*:/gi)].length;
  return answerCount >= 2 || /which payment providers[^\n]*\n[^\n]*stripe/i.test(roundSection)
    && /what currencies[^\n]*\n[^\n]*\w/i.test(roundSection);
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
  const server = http.createServer(async (request, response) => {
    const url = new URL(request.url ?? '/', 'http://localhost');
    if (request.method === 'GET' && url.pathname === '/api/tags') {
      sendJson(response, 200, { models: [{ name: MODEL, model: MODEL, modified_at: '2026-01-01T00:00:00Z', size: 1, digest: 'stub', details: { format: 'stub', family: 'stub', families: ['stub'], parameter_size: '0', quantization_level: 'stub' } }] });
      return;
    }
    if (request.method === 'GET' && url.pathname === '/__stub/calls') {
      sendJson(response, 200, counts);
      return;
    }
    if (request.method === 'POST' && url.pathname === '/__stub/reset') {
      for (const key of Object.keys(counts)) counts[key] = 0;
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
