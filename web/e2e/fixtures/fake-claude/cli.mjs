// Fake Claude Code CLI for E2E (contract C10, A2, A14; ADR 0153). Node built-ins only. Never prints the credential.
import { once } from 'node:events';

const VERSION = '2.1.339 (Claude Code)';
const VALUE_FLAGS = new Set(['--output-format', '--json-schema', '--model', '--system-prompt', '--tools', '--disallowedTools',
  '--permission-mode', '--max-turns', '--max-budget-usd', '--setting-sources', '--settings']);
const BOOLEAN_FLAGS = new Set(['-p', '--print', '--strict-mcp-config', '--no-session-persistence', '--bare', '--version', '-v']);
const NIL_ID = '00000000-0000-0000-0000-000000000000';

class CliExit extends Error {
  constructor(code, message) { super(message); this.code = code; }
}

function parseArguments(argv) {
  const flags = new Map();
  for (let i = 0; i < argv.length; i++) {
    const equals = argv[i].startsWith('--') ? argv[i].indexOf('=') : -1;
    const name = equals < 0 ? argv[i] : argv[i].slice(0, equals);
    if (BOOLEAN_FLAGS.has(name) && equals < 0) flags.set(name, true);
    else if (VALUE_FLAGS.has(name)) {
      const value = equals < 0 ? argv[++i] : argv[i].slice(equals + 1);
      if (value === undefined) throw new CliExit(1, `error: option '${name}' argument missing`);
      flags.set(name, value);
    } else if (name.startsWith('-')) throw new CliExit(1, `error: unknown option '${name}'`);
    // The prompt travels on stdin only (C3): a positional argument is a bug of the caller.
    else throw new CliExit(1, 'error: unexpected argument');
  }
  return flags;
}

const DENY_FILE_READS = '{"permissions":{"deny":["Read(//**)","Read(~/**)"]}}';

function checkIsolation(flags) {
  const refuse = (reason) => { throw new CliExit(2, `fake-claude refused: ${reason}`); };
  if (flags.get('--tools') !== '') refuse('--tools must be ""');
  if (flags.get('--disallowedTools') !== 'mcp__*') refuse('--disallowedTools must be "mcp__*"');
  if (!flags.has('--strict-mcp-config')) refuse('--strict-mcp-config is required');
  // Review 1 R1-01 / R1-09: the rest of the isolation of ADR 0148 is enforced too, so an E2E run fails if the adapter drops it.
  if (flags.get('--setting-sources') !== '') refuse('--setting-sources must be ""');
  if (flags.get('--permission-mode') !== 'dontAsk') refuse('--permission-mode must be "dontAsk"');
  if (!flags.has('--no-session-persistence')) refuse('--no-session-persistence is required');
  if (flags.get('--settings') !== DENY_FILE_READS) refuse('--settings must deny every file read');
  if (process.env.CLAUDE_CODE_DISABLE_ATTACHMENTS !== '1') refuse('CLAUDE_CODE_DISABLE_ATTACHMENTS=1 is required');
  const oauth = Boolean(process.env.CLAUDE_CODE_OAUTH_TOKEN);
  if (oauth === Boolean(process.env.ANTHROPIC_API_KEY)) refuse('exactly one credential variable must be set');
  if (oauth && flags.has('--bare')) refuse('--bare cannot be used with CLAUDE_CODE_OAUTH_TOKEN');
}

async function readStdin() {
  const chunks = [];
  for await (const chunk of process.stdin) chunks.push(chunk);
  return Buffer.concat(chunks).toString('utf8');
}

// A11: `<<<USER>>>` / `<<<ASSISTANT>>>` on their own line. Text without a marker counts as one user message.
function messagesFrom(stdin) {
  const parts = stdin.replace(/\r\n/g, '\n').split(/^<<<(USER|ASSISTANT)>>>$/m);
  if (parts.length === 1) return [{ role: 'user', content: stdin }];
  const messages = [];
  for (let i = 1; i < parts.length; i += 2) messages.push({ role: parts[i].toLowerCase(), content: parts[i + 1].trim() });
  return messages;
}

function result(fields) {
  return {
    type: 'result', subtype: 'success', is_error: false, api_error: null, api_error_status: null, terminal_reason: 'completed',
    stop_reason: 'end_turn', result: '', num_turns: 2, duration_ms: 20, duration_api_ms: 10, session_id: NIL_ID, uuid: NIL_ID,
    total_cost_usd: 0, usage: usageOf(0, 0), modelUsage: {}, permission_denials: [], _synthesized: 'fake-claude (ADR 0153)',
    ...fields,
  };
}

function usageOf(input, output) {
  return { input_tokens: input, output_tokens: output, cache_creation_input_tokens: 0, cache_read_input_tokens: 0 };
}

function spent(model, input, output, cost) {
  return {
    total_cost_usd: cost,
    usage: usageOf(input, output),
    modelUsage: { [model]: { inputTokens: input, outputTokens: output, cacheReadInputTokens: 0, cacheCreationInputTokens: 0, costUSD: cost } },
  };
}

function success(model, text, input, output) {
  const cost = Number(((input * 3 + output * 15) / 1_000_000).toFixed(6));
  const fields = { result: text, ...spent(model, input, output, cost) };
  // Like the real CLI, structured_output exists only when the answer is valid JSON; [stub:garbage] has none.
  try { fields.structured_output = JSON.parse(text); } catch { /* plain text answer */ }
  return result(fields);
}

function failure(apiError, text, extra = {}) {
  return result({ is_error: true, api_error: apiError, terminal_reason: 'api_error', stop_reason: 'stop_sequence', result: text, num_turns: 1, ...extra });
}

// The scenarios live in the llm-stub only. Each CLI call is a new process, so the stateful ones (pipeline-bounce1,
// pipeline-retry-pass) need the long-running llm-stub service; "inprocess" starts a throwaway one for isolated checks.
async function askStub(model, schema, messages) {
  let url = process.env.FAKE_CLAUDE_STUB_URL || 'http://llm-stub:11434';
  let server;
  if (url === 'inprocess') {
    console.log = console.error; // the stub logs to stdout, which here carries the result only
    const { createStubServer } = await import('../llm-stub/server.mjs');
    server = createStubServer().listen(0, '127.0.0.1');
    await once(server, 'listening');
    url = `http://127.0.0.1:${server.address().port}`;
  }
  try {
    const response = await fetch(`${url}/api/chat`, {
      method: 'POST', headers: { 'content-type': 'application/json' },
      body: JSON.stringify({ model, stream: false, format: schema, messages }),
    });
    if (!response.ok) throw new Error(`stub status ${response.status}`);
    return await response.json();
  } finally {
    server?.close();
    server?.closeAllConnections();
  }
}

async function answer(flags, stdin) {
  const model = flags.get('--model') ?? 'sonnet';
  // The TestAiProvider prompt is fixed, so the cc-* markers are also read from --model (free text, C2).
  const marked = (name) => stdin.includes(`[stub:${name}]`) || model.includes(`[stub:${name}]`);

  if (marked('cc-auth')) {
    return failure('authentication_failed', 'Failed to authenticate. API Error: 401 invalid credential', { api_error_status: 401 });
  }
  if (marked('cc-budget')) {
    const cap = Number(flags.get('--max-budget-usd') ?? '0.01');
    return failure(null, `Reached maximum budget ($${cap})`, {
      subtype: 'error_max_budget_usd', terminal_reason: 'budget_exhausted', ...spent(model, 100, 50, cap),
    });
  }
  if (marked('cc-slow')) await new Promise((resolve) => setTimeout(resolve, 30_000));

  let schema;
  try { schema = JSON.parse(flags.get('--json-schema') ?? '{}'); } catch { throw new CliExit(1, 'error: --json-schema is not valid JSON'); }
  // The llm-stub has no script for the connection probe (TestAiProvider).
  if (schema?.properties?.ok) return success(model, '{"ok":true}', 20, 5);

  const system = flags.get('--system-prompt');
  const messages = [...(system ? [{ role: 'system', content: system }] : []), ...messagesFrom(stdin)];
  try {
    const reply = await askStub(model, schema, messages);
    return success(model, reply.message.content, reply.prompt_eval_count, reply.eval_count);
  } catch {
    return failure('server_error', 'API Error: the fake CLI could not reach the llm-stub');
  }
}

async function main() {
  const flags = parseArguments(process.argv.slice(2));
  if (flags.has('--version') || flags.has('-v')) {
    process.stdout.write(`${VERSION}\n`);
    return;
  }
  checkIsolation(flags);
  const output = await answer(flags, await readStdin());
  process.stdout.write(`${JSON.stringify(output)}\n`);
  process.exitCode = output.is_error ? 1 : 0;
}

process.on('SIGINT', () => process.exit(130));
process.on('SIGTERM', () => process.exit(143));

main().catch((error) => {
  process.stderr.write(`${error instanceof CliExit ? error.message : 'fake-claude failed'}\n`);
  process.exitCode = error instanceof CliExit ? error.code : 1;
});
