// Test-only Git host (G9, ADR 0166): an HTTPS Git server with receive-pack in front of `git http-backend`, and fakes of the pull
// request APIs of GitHub, GitLab and Bitbucket Cloud. See README.md. It uses only Node built-ins and the `git` and `openssl` of the image.
import { execFileSync, spawn } from 'node:child_process';
import { randomUUID } from 'node:crypto';
import fs from 'node:fs';
import http from 'node:http';
import https from 'node:https';
import path from 'node:path';
import zlib from 'node:zlib';
import { createApis } from './apis.mjs';

const TOKEN = process.env.GIT_HOST_TOKEN ?? 'fake-taskpilot-e2e-token-not-a-credential';
const USER = 'x-access-token';
const ROOT = process.env.GIT_HOST_ROOT ?? '/srv/git';
const CA_DIR = process.env.GIT_HOST_CA_DIR ?? '/ca';
const HTTPS_PORT = Number(process.env.GIT_HOST_HTTPS_PORT ?? 443);
const CONTROL_PORT = Number(process.env.GIT_HOST_CONTROL_PORT ?? 8080);

/** Web host -> vendor; `plain` is an allow-listed host without a pull request adapter (G5). */
const WEB_HOSTS = { 'github.e2e.test': 'github', 'gitlab.e2e.test': 'gitlab', 'bitbucket.e2e.test': 'bitbucket', 'plain.e2e.test': 'plain' };
const API_HOSTS = { 'api.github.e2e.test': 'github', 'gitlab.e2e.test': 'gitlab', 'api.bitbucket.e2e.test': 'bitbucket' };

/** "host/owner/name" -> repository state. */
const repositories = new Map();

// ---- git ----

const gitEnvironment = {
  PATH: process.env.PATH, HOME: ROOT, GIT_CONFIG_NOSYSTEM: '1', GIT_CONFIG_GLOBAL: '/dev/null', GIT_TERMINAL_PROMPT: '0',
};

function git(repository, args, { input, env } = {}) {
  return execFileSync('git', args, { cwd: repository.dir, env: { ...gitEnvironment, ...env }, input, encoding: 'utf8', maxBuffer: 64 * 1024 * 1024, stdio: ['pipe', 'pipe', 'pipe'] });
}

const refsOf = (repository) => Object.fromEntries(git(repository, ['for-each-ref', '--format=%(refname) %(objectname)'])
  .split('\n').filter(Boolean).map((line) => line.split(' ')));
const headOf = (repository, branch) => refsOf(repository)[`refs/heads/${branch}`] ?? null;

/** Commits files on top of a branch (or of `from`), as somebody else would. `null` as content deletes the file. */
function commit(repository, { branch, files, from, message = 'Change by a person' }) {
  const parent = from ? headOf(repository, from) ?? from : headOf(repository, branch);
  const index = path.join(ROOT, `index-${randomUUID()}`);
  const env = {
    GIT_INDEX_FILE: index, GIT_AUTHOR_NAME: 'A Person', GIT_AUTHOR_EMAIL: 'person@example.invalid',
    GIT_COMMITTER_NAME: 'A Person', GIT_COMMITTER_EMAIL: 'person@example.invalid',
  };
  try {
    if (parent) git(repository, ['read-tree', parent], { env });
    for (const [file, content] of Object.entries(files)) {
      if (content === null) { git(repository, ['update-index', '--index-info'], { env, input: `0 ${'0'.repeat(40)}\t${file}\n` }); continue; }
      const blob = git(repository, ['hash-object', '-w', '--stdin'], { input: content }).trim();
      git(repository, ['update-index', '--add', '--cacheinfo', `100644,${blob},${file}`], { env });
    }
    const tree = git(repository, ['write-tree'], { env }).trim();
    const sha = git(repository, ['commit-tree', tree, ...(parent ? ['-p', parent] : [])], { env, input: `${message}\n` }).trim();
    git(repository, ['update-ref', `refs/heads/${branch}`, sha]);
    return sha;
  } finally {
    fs.rmSync(index, { force: true });
  }
}

function describeCommit(repository, revision) {
  const raw = git(repository, ['cat-file', 'commit', revision]);
  const split = raw.indexOf('\n\n');
  const headers = raw.slice(0, split).split('\n').map((line) => [line.slice(0, line.indexOf(' ')), line.slice(line.indexOf(' ') + 1)]);
  const person = (name) => {
    const [, who, email, seconds, zone] = /^(.*) <(.*)> (\d+) (\S+)$/.exec(headers.find(([key]) => key === name)[1]);
    return { name: who, email, seconds: Number(seconds), zone };
  };
  const sha = git(repository, ['rev-parse', `${revision}^{commit}`]).trim();
  const parents = headers.filter(([key]) => key === 'parent').map(([, value]) => value);
  const changes = git(repository, ['diff-tree', '-r', '--root', '--no-commit-id', '--no-renames', sha]).split('\n').filter(Boolean).map((line) => {
    const [meta, file] = line.split('\t');
    const [, mode, , , status] = meta.split(' ');
    return { path: file, status, mode, content: status === 'D' ? null : git(repository, ['show', `${sha}:${file}`]) };
  });
  return { sha, parents, author: person('author'), committer: person('committer'), message: raw.slice(split + 2), changes };
}

// ---- Certificate: made at every start, only the authority's certificate leaves the container ----

function createCertificate() {
  const dir = fs.mkdtempSync('/tmp/git-host-tls-');
  const openssl = (...args) => execFileSync('openssl', args, { cwd: dir, stdio: 'pipe' });
  openssl('req', '-x509', '-newkey', 'rsa:2048', '-nodes', '-days', '7', '-subj', '/CN=TaskPilot E2E test authority', '-keyout', 'ca.key', '-out', 'ca.crt',
    '-addext', 'basicConstraints=critical,CA:TRUE', '-addext', 'keyUsage=critical,keyCertSign,cRLSign');
  openssl('req', '-newkey', 'rsa:2048', '-nodes', '-subj', '/CN=git-host', '-keyout', 'server.key', '-out', 'server.csr');
  const names = [...new Set([...Object.keys(WEB_HOSTS), ...Object.keys(API_HOSTS)])];
  fs.writeFileSync(path.join(dir, 'server.ext'), `basicConstraints=CA:FALSE\nextendedKeyUsage=serverAuth\nsubjectAltName=${names.map((name) => `DNS:${name}`).join(',')}\n`);
  openssl('x509', '-req', '-days', '7', '-in', 'server.csr', '-CA', 'ca.crt', '-CAkey', 'ca.key', '-CAcreateserial', '-extfile', 'server.ext', '-out', 'server.crt');
  const read = (name) => fs.readFileSync(path.join(dir, name));
  const made = { key: read('server.key'), cert: read('server.crt'), ca: read('ca.crt') };
  fs.rmSync(dir, { recursive: true, force: true });
  return made;
}

// ---- Shared request helpers ----

async function readBody(request) {
  const chunks = [];
  for await (const chunk of request) chunks.push(chunk);
  const body = Buffer.concat(chunks);
  return request.headers['content-encoding'] === 'gzip' ? zlib.gunzipSync(body) : body;
}

function sendJson(response, status, value, headers = {}) {
  if (response.destroyed) return;
  response.writeHead(status, { 'content-type': 'application/json; charset=utf-8', ...headers });
  response.end(value === undefined ? '' : JSON.stringify(value));
}

/** Resolves true when the test releases the point, false when the client went away first. No point set: true at once. */
function waitAt(repository, point, response) {
  if (repository.hold !== point) return Promise.resolve(true);
  return new Promise((resolve) => {
    const entry = { point, release: () => done(true) };
    const gone = () => done(false);
    function done(alive) {
      repository.held.delete(entry);
      response.off('close', gone);
      resolve(alive);
    }
    repository.held.add(entry);
    response.on('close', gone);
  });
}

// ---- Git over HTTPS ----

async function serveGit(request, response, url, vendorHost) {
  const match = /^\/(.+?)(?:\.git)?\/(info\/refs|git-upload-pack|git-receive-pack)$/.exec(url.pathname);
  if (!match) { response.writeHead(404).end('Not Found'); return; }
  const [, name, operation] = match;
  const repository = repositories.get(`${vendorHost}/${name}`);
  const service = operation === 'info/refs' ? url.searchParams.get('service') : operation;
  const writing = service === 'git-receive-pack';
  const step = operation === 'info/refs' ? (writing ? 'push-advertisement' : 'fetch-advertisement') : writing ? 'push' : 'fetch';
  const authorized = request.headers.authorization === `Basic ${Buffer.from(`${USER}:${TOKEN}`).toString('base64')}`;
  const body = await readBody(request);
  const log = (status) => repository?.requests.push({ kind: 'git', step, status, authorization: !request.headers.authorization ? 'none' : authorized ? 'valid' : 'invalid' });

  if (!authorized || !repository?.permissions.token) {
    log(401);
    response.writeHead(401, { 'www-authenticate': 'Basic realm="git"' }).end('Authentication failed');
    return;
  }
  if (writing && !repository.permissions.write) {
    log(403);
    response.writeHead(403, { 'content-type': 'text/plain' }).end('Write access to repository not granted.');
    return;
  }
  if (!await waitAt(repository, step, response)) { log('abandoned'); return; }
  if (step === 'push' && repository.moveBeforePush) {
    const move = repository.moveBeforePush;
    repository.moveBeforePush = null;
    commit(repository, move);
  }

  const answer = await runBackend(repository, request, url, `/${repository.folder}/${operation}`, body);
  if (step === 'push' && !await waitAt(repository, 'push-answer', response)) { log('answer lost'); return; }
  log(answer.status);
  if (!response.destroyed) response.writeHead(answer.status, answer.headers).end(answer.body);
}

/** One CGI exchange with `git http-backend`. */
function runBackend(repository, request, url, pathInfo, body) {
  return new Promise((resolve, reject) => {
    const child = spawn('git', ['http-backend'], {
      cwd: repository.dir,
      env: {
        ...gitEnvironment, GIT_PROJECT_ROOT: ROOT, GIT_HTTP_EXPORT_ALL: '1', REQUEST_METHOD: request.method, PATH_INFO: pathInfo,
        QUERY_STRING: url.search.slice(1), CONTENT_TYPE: request.headers['content-type'] ?? '', CONTENT_LENGTH: String(body.length),
        REMOTE_USER: USER, REMOTE_ADDR: '127.0.0.1', ...(request.headers['git-protocol'] ? { GIT_PROTOCOL: request.headers['git-protocol'] } : {}),
      },
    });
    const output = [];
    child.stdout.on('data', (chunk) => output.push(chunk));
    child.stderr.on('data', (chunk) => console.log(`git: ${String(chunk).trim()}`));
    child.stdin.on('error', () => {}); // it may answer without reading the request
    child.on('error', reject);
    child.on('close', () => {
      const raw = Buffer.concat(output);
      const end = raw.indexOf('\r\n\r\n');
      if (end < 0) { resolve({ status: 500, headers: {}, body: 'git http-backend failed' }); return; }
      const headers = {};
      let status = 200;
      for (const line of raw.subarray(0, end).toString('latin1').split('\r\n')) {
        const [key, value] = [line.slice(0, line.indexOf(':')), line.slice(line.indexOf(':') + 1).trim()];
        if (key.toLowerCase() === 'status') status = Number.parseInt(value, 10);
        else headers[key] = value;
      }
      resolve({ status, headers, body: raw.subarray(end + 4) });
    });
    child.stdin.end(body);
  });
}

// ---- Pull request APIs ----

const apis = createApis({ repositories, token: TOKEN, headOf, refsOf });

async function serveApi(request, response, url, vendor, webHost) {
  const text = (await readBody(request)).toString('utf8');
  let body;
  try { body = text === '' ? undefined : JSON.parse(text); } catch { sendJson(response, 400, { message: 'Problems parsing JSON' }); return; }
  const target = apis.find(vendor, webHost, url);
  const entry = { kind: 'api', method: request.method, path: url.pathname, query: url.search, body, status: 0, authorization: apis.authorization(vendor, request) };
  target?.repository.requests.push(entry);
  if (target && !await waitAt(target.repository, 'api', response)) { entry.status = 'abandoned'; return; }
  const answer = apis.answer(vendor, target, request, url, body);
  entry.status = answer.status;
  sendJson(response, answer.status, answer.body, answer.headers);
}

function serve(request, response) {
  const url = new URL(request.url ?? '/', `https://${request.headers.host}`);
  const host = url.hostname;
  const isApi = API_HOSTS[host] && (host !== 'gitlab.e2e.test' || url.pathname.startsWith('/api/v4/'));
  const work = isApi ? serveApi(request, response, url, API_HOSTS[host], host.replace(/^api\./, ''))
    : WEB_HOSTS[host] ? serveGit(request, response, url, host)
      : Promise.reject(new Error(`unknown host ${host}`));
  work.catch((error) => {
    console.log(`error: ${error.message}`);
    if (!response.headersSent && !response.destroyed) response.writeHead(500).end();
  });
}

// ---- Control: what the tests set and read (published on 127.0.0.1 only) ----

const BASE_FILES = {
  README: 'Hello World!\n',
  'src/app.txt': 'first line\nsecond line\n',
};

const control = {
  'GET /health': () => ({ ok: true }),

  /** A new repository with `main` and, when asked, more branches at the same commit. `head` is the default branch it names (symref=HEAD). */
  'POST /repositories': (_, { host = 'github.e2e.test', name, files = BASE_FILES, branches = [], head = 'main' }) => {
    const id = `${host}/${name}`;
    if (!WEB_HOSTS[host] || !/^[\w-]+(\/[\w.-]+)+$/.test(name)) throw new Error('unknown host or bad name');
    if (repositories.has(id)) throw new Error(`${id} exists`);
    const folder = `${randomUUID()}.git`;
    const repository = {
      id, host, name, vendor: WEB_HOSTS[host], folder, dir: path.join(ROOT, folder), number: repositories.size + 1,
      permissions: { token: true, write: true, pullRequests: true }, hold: null, held: new Set(), moveBeforePush: null, apiFailure: null,
      pullRequests: [], comments: [], requests: [], nextNumber: 1,
    };
    fs.mkdirSync(repository.dir, { recursive: true });
    git(repository, ['init', '--quiet', '--bare', '--initial-branch=main', '.']);
    for (const [key, value] of [['http.receivepack', 'true'], ['receive.autogc', 'false'], ['gc.auto', '0']]) git(repository, ['config', key, value]);
    commit(repository, { branch: 'main', files, message: 'Initial commit' });
    for (const branch of branches) git(repository, ['update-ref', `refs/heads/${branch}`, 'refs/heads/main']);
    if (!headOf(repository, head)) throw new Error('head names no branch');
    git(repository, ['symbolic-ref', 'HEAD', `refs/heads/${head}`]);
    repositories.set(id, repository);
    return { id, url: `https://${host}/${name}`, refs: refsOf(repository) };
  },

  'GET /repository': (repository) => ({
    id: repository.id, refs: refsOf(repository), pullRequests: repository.pullRequests, comments: repository.comments,
    requests: repository.requests, held: [...repository.held].map((entry) => entry.point),
  }),

  /** Scenario of a repository: `permissions`, `apiFailure` ({method,status,headers,body,times}), `hold` (a point or null), `moveBeforePush`. */
  'PATCH /repository': (repository, change) => {
    if (change.permissions) Object.assign(repository.permissions, change.permissions);
    for (const key of ['apiFailure', 'hold', 'moveBeforePush']) if (key in change) repository[key] = change[key];
    return { ok: true };
  },

  'DELETE /repository': (repository) => {
    for (const entry of [...repository.held]) entry.release();
    repositories.delete(repository.id);
    fs.rmSync(repository.dir, { recursive: true, force: true });
    return { ok: true };
  },

  /** Lets every waiting request go on, and later ones too. */
  'POST /release': (repository) => {
    repository.hold = null;
    for (const entry of [...repository.held]) entry.release();
    return { ok: true };
  },

  'POST /commits': (repository, input) => ({ sha: commit(repository, input) }),
  'GET /commit': (repository, _, url) => describeCommit(repository, url.searchParams.get('revision')),
  'GET /log': (repository, _, url) => ({
    commits: git(repository, ['rev-list', url.searchParams.get('revision')]).split('\n').filter(Boolean),
    fsck: git(repository, ['fsck', '--full', '--strict', '--no-dangling']).trim(),
  }),
  /** A pull request that somebody else opened: `state` in the words of the vendor, `fork` for a source in another repository. */
  'POST /pull-requests': (repository, input) => apis.addPullRequest(repository, input),
};

async function serveControl(request, response) {
  const url = new URL(request.url ?? '/', 'http://localhost');
  const handler = control[`${request.method} ${url.pathname}`];
  if (!handler) { sendJson(response, 404, { error: 'not found' }); return; }
  try {
    const text = (await readBody(request)).toString('utf8');
    const needsRepository = !['/health', '/repositories'].includes(url.pathname);
    const repository = repositories.get(url.searchParams.get('repository'));
    if (needsRepository && !repository) { sendJson(response, 404, { error: 'no such repository' }); return; }
    sendJson(response, 200, handler(repository, text === '' ? {} : JSON.parse(text), url));
  } catch (error) {
    sendJson(response, 400, { error: error.message });
  }
}

fs.mkdirSync(ROOT, { recursive: true }); // a tmpfs in compose: every start begins empty
const { key, cert, ca } = createCertificate();
fs.mkdirSync(CA_DIR, { recursive: true });
fs.writeFileSync(path.join(CA_DIR, 'ca.crt'), ca, { mode: 0o644 });
https.createServer({ key, cert }, serve).listen(HTTPS_PORT, '0.0.0.0', () => {
  http.createServer(serveControl).listen(CONTROL_PORT, '0.0.0.0', () => console.log('git host listening'));
});
process.on('SIGTERM', () => process.exit(0));
