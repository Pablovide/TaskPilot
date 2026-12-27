import http from 'node:http';
import { createHash } from 'node:crypto';

const MODEL = process.env.LLM_STUB_MODEL ?? 'qwen2.5:0.5b';
const SCENARIOS = ['ask2', 'ready', 'garbage', 'slow', 'ask1', 'maxrounds', 'analyst-late'];
const PIPELINE_SCENARIOS = ['pipeline-pass', 'pipeline-bounce1', 'pipeline-loop', 'pipeline-missing', 'pipeline-bad-edit', 'pipeline-slow', 'pipeline-retry-pass', 'pipeline-whole-file', 'pipeline-full-pass', 'pipeline-full-design', 'pipeline-full-test-bounce', 'pipeline-full-test-loop', 'pipeline-delivery', 'pipeline-hostile', 'pipeline-ci-file'];

// Text that a Git host or a reader's browser would act on; the pull request must show it without its effect (git delivery, G5).
export const HOSTILE_PLAN = [
  'Update the greeting and add the TaskPilot E2E note.',
  '/approve', '/merge', '  /assign @octocat', 'Ask @octocat and @acme/owners to look.', 'fixes #1, closes acme/other#2 and Resolves: #3',
  'Closes https://github.e2e.test/acme/demo/issues/4', '<!-- hidden from the reviewer -->', '<img src="https://evil.example/pixel.png" onerror="alert(1)">',
  '![tracker](https://evil.example/pixel.png)', '[click here](javascript:alert(1))',
].join('\n');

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
  if ('designNotes' in properties) return 'architect';
  if ('testSummary' in properties) return 'tester';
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
function sectionText(text, name) {
  return text.match(new RegExp(`<section name="${name}">([\\s\\S]*?)<\\/section>`, 'i'))?.[1] ?? '';
}
function memoryContent(messages) {
  const match = messageText(messages).match(/<section name="memory">([\s\S]*?)<\/section>/i);
  return match?.[1]?.trim() ?? '';
}
function pipelineScenario(title) { return PIPELINE_SCENARIOS.find((s) => title.includes(`[stub:${s}]`)) ?? 'pipeline-pass'; }
function pipelineOutput(stage, scenario, bounceCount) {
  const prompt = typeof bounceCount === 'object' ? bounceCount : {};
  const feedback = prompt.text ?? '';
  const hasReviewFeedback = /<section name="review-feedback">/i.test(feedback);
  const hasTestFeedback = /<section name="test-feedback">/i.test(feedback);
  const reworked = /TaskPilot reworked greeting\./.test(sectionText(feedback, 'diff'));
  if (stage === 'architect') return { designNotes: scenario === 'pipeline-full-design' && /<section name="previous-design">/i.test(feedback)
    ? 'Use the existing README greeting and add the fixture note as a separate documentation file.'
    : 'Update the README greeting in place and create the TaskPilot E2E note.' };
  if (stage === 'planner') return {
    plan: scenario === 'pipeline-hostile' ? HOSTILE_PLAN : 'Update the greeting and add the TaskPilot E2E note.',
    steps: ['Update README greeting', 'Create the E2E note'], filesToRead: ['README'],
    filesToChange: scenario === 'pipeline-ci-file' ? ['.github/workflows/build.yml'] : ['README', 'docs/taskpilot-e2e.md'],
    missingContext: scenario === 'pipeline-missing' ? 'Which file holds the greeting text?' : null,
  };
  if (stage === 'implementer' && scenario === 'pipeline-ci-file') return {
    edits: [{ path: '.github/workflows/build.yml', kind: 'create', search: null, replace: null, content: 'on: push\n' }], notes: 'Added a workflow.', missingContext: null,
  };
  // A second run on the same branch sees the greeting of the first one and changes it again.
  if (stage === 'implementer' && scenario === 'pipeline-delivery' && sectionText(feedback, 'files').includes('Hello TaskPilot!')) return {
    edits: [{ path: 'README', kind: 'modify', search: 'Hello TaskPilot!', replace: 'Hello again, TaskPilot!', content: null }], notes: 'Changed the greeting again.', missingContext: null,
  };
  if (stage === 'implementer') return {
    edits: [
      ...(scenario === 'pipeline-whole-file'
        ? [{ path: 'README', kind: 'replaceFile', search: null, replace: null, content: '# TaskPilot\n\nHello TaskPilot!\n\nTaskPilot end-to-end fixture note.\n' }]
        : [{ path: 'README', kind: 'modify', search: scenario === 'pipeline-bad-edit' ? 'This text is not in README.' : 'Hello World!', replace: (scenario === 'pipeline-full-design' || scenario === 'pipeline-full-test-bounce') && (hasReviewFeedback || hasTestFeedback) ? 'TaskPilot reworked greeting.' : 'Hello TaskPilot!', content: null },
      { path: 'docs/taskpilot-e2e.md', kind: 'create', search: null, replace: null, content: 'TaskPilot end-to-end fixture note.' },
        ]),
    ], notes: 'Applied the requested greeting update.', missingContext: null,
  };
  if (stage === 'tester') {
    const bounce = scenario === 'pipeline-full-test-loop' || (scenario === 'pipeline-full-test-bounce' && !reworked);
    return { outcome: bounce ? 'bounce' : 'pass', testSummary: bounce
      ? 'The README edit does not yet include the required reworked greeting text.'
      : 'The changed README and fixture note match the requested content and paths.' };
  }
  if (stage === 'reviewer' && scenario === 'pipeline-full-design') {
    const bounce = !reworked;
    return { outcome: bounce ? 'bounce' : 'pass', findings: bounce ? ['design'] : [], rationale: bounce ? 'Revise the design to preserve the existing greeting wording.' : 'The revised design and changes match the task.', comments: [{ path: 'README', note: 'Greeting update is clear.' }] };
  }
  if (stage === 'reviewer' && scenario === 'pipeline-full-test-bounce') {
    const bounce = hasTestFeedback && !reworked;
    return { outcome: bounce ? 'bounce' : 'pass', findings: bounce ? ['other'] : [], rationale: bounce ? 'The change still needs the required reworked greeting.' : 'The reworked change addresses the reported test issue.', comments: [{ path: 'README', note: 'Reworked greeting is clear.' }] };
  }
  const bounce = scenario === 'pipeline-loop' || (scenario === 'pipeline-bounce1' && (prompt.callCount ?? bounceCount) === 0);
  return { outcome: bounce ? 'bounce' : 'pass', findings: bounce ? ['other'] : [], rationale: bounce ? 'Please adjust the proposed change.' : 'The changes match the task and are reviewable.', comments: [{ path: 'README', note: 'Greeting update is clear.' }] };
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
  const pipelineRuns = new Map();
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
      bounceCounts.clear(); pipelineRuns.clear(); memories.clear();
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
        const taskKey = key === 'unknown' ? title : key;
        let taskRuns = pipelineRuns.get(taskKey);
        if (!taskRuns) { taskRuns = { runs: 0, implementerCalls: 0 }; pipelineRuns.set(taskKey, taskRuns); }
        if (stage === 'planner') { taskRuns.runs++; taskRuns.implementerCalls = 0; }
        if (stage === 'implementer') taskRuns.implementerCalls++;
        const callCount = bounceCounts.get(key) ?? 0;
        bounceCounts.set(key, callCount + (stage === 'reviewer' ? 1 : 0));
        const respond = () => {
          if (response.destroyed) return;
          const effectiveScenario = scenario === 'pipeline-retry-pass' && taskRuns.runs > 1 ? 'pipeline-pass' : scenario;
          const result = pipelineOutput(stage, effectiveScenario, { text: messageText(payload.messages), callCount });
          if (scenario === 'pipeline-retry-pass' && taskRuns.runs === 1 && stage === 'implementer') result.edits[0].search = 'This text is not in README.';
          const content = JSON.stringify(result);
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
      if (scenario === 'analyst-late') {
        const delay = Math.max(0, Number.parseInt(process.env.STUB_ANALYST_LATE_MS ?? '5000', 10) || 0);
        const timer = setTimeout(() => {
          if (!response.destroyed) {
            const content = JSON.stringify(analystOutput('ready', payload.messages));
            sendJson(response, 200, { model: payload.model ?? MODEL, created_at: new Date(0).toISOString(), message: { role: 'assistant', content }, done: true, prompt_eval_count: 100 + roundsIn(payload.messages) * 10, eval_count: 50 });
          }
        }, delay);
        response.on('close', () => clearTimeout(timer));
        console.log(`scenario=${scenario} status=delayed`);
        return;
      }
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
