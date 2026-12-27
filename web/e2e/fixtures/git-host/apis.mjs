// Fakes of the pull request APIs, in the shape of the vendors' documentation (links in ADR 0167), not of TaskPilot's adapters:
// GitHub REST 2022-11-28, GitLab REST v4, Bitbucket Cloud REST 2.0. Only what an integration needs is there; what it would get wrong
// against the real host (no User-Agent, a page that is too large, a head without its owner) is refused here too.

const now = () => new Date().toISOString();

export function createApis({ repositories, token, headOf, refsOf }) {
  const paged = (url, sizeName, standard, maximum) => ({
    page: Math.max(1, Number(url.searchParams.get('page') ?? 1)),
    size: Math.min(maximum, Math.max(1, Number(url.searchParams.get(sizeName) ?? standard))),
  });
  const slice = (items, { page, size }) => items.slice((page - 1) * size, page * size);

  /** RFC 8288 `Link` header with the next page, as GitHub and GitLab send it. */
  function nextLink(url, items, { page, size }) {
    if (page * size >= items.length) return {};
    const next = new URL(url);
    next.searchParams.set('page', String(page + 1));
    return { link: `<${next.href}>; rel="next"` };
  }

  /** A stored pull request is neutral; each vendor renders it. `state`: open, closed or merged. */
  function add(repository, { title, body = '', source, target = 'main', state = 'open', fork = false, by = 'person' }) {
    const item = { number: repository.nextNumber++, title, body, source, target, state, fork, by, createdAt: now(), sha: headOf(repository, source) };
    repository.pullRequests.push(item);
    return item;
  }

  function addComment(repository, number, body) {
    const comment = { id: repository.comments.length + 1, number, body, createdAt: now() };
    repository.comments.push(comment);
    return comment;
  }

  const openTwin = (repository, source, target) =>
    repository.pullRequests.find((item) => !item.fork && item.state === 'open' && item.source === source && item.target === target);
  const hasBranch = (repository, branch) => typeof branch === 'string' && `refs/heads/${branch}` in refsOf(repository);

  // ---- GitHub ----

  const github = {
    path: /^\/repos\/([^/]+\/[^/]+)(\/.*)$/,
    authorized: (request) => request.headers.authorization === `Bearer ${token}`,
    unauthorized: { status: 401, body: { message: 'Bad credentials', documentation_url: 'https://docs.github.com/rest', status: '401' } },
    forbidden: { status: 403, body: { message: 'Resource not accessible by personal access token', documentation_url: 'https://docs.github.com/rest/pulls/pulls#create-a-pull-request', status: '403' } },
    notFound: { status: 404, body: { message: 'Not Found', documentation_url: 'https://docs.github.com/rest', status: '404' } },
    invalid: (errors) => ({ status: 422, body: { message: 'Validation Failed', errors, documentation_url: 'https://docs.github.com/rest/pulls/pulls#create-a-pull-request', status: '422' } }),
    render(repository, item) {
      const [owner, name] = repository.name.split('/');
      const api = `https://api.${repository.host}/repos/${repository.name}`;
      const web = `https://${repository.host}/${repository.name}/pull/${item.number}`;
      const user = { login: item.by, id: 7, type: 'User', site_admin: false };
      const repo = (login) => ({ id: repository.number, name, full_name: `${login}/${name}`, private: true, owner: { login, id: 8, type: 'Organization' }, fork: login !== owner });
      const headOwner = item.fork ? 'somebody-else' : owner;
      return {
        url: `${api}/pulls/${item.number}`, id: 1000 + item.number, node_id: `PR_${item.number}`, html_url: web, diff_url: `${web}.diff`, patch_url: `${web}.patch`,
        issue_url: `${api}/issues/${item.number}`, comments_url: `${api}/issues/${item.number}/comments`, number: item.number,
        state: item.state === 'open' ? 'open' : 'closed', locked: false, title: item.title, user, body: item.body, labels: [], milestone: null,
        created_at: item.createdAt, updated_at: item.createdAt, closed_at: item.state === 'open' ? null : item.createdAt,
        merged_at: item.state === 'merged' ? item.createdAt : null, merge_commit_sha: null, assignee: null, assignees: [], requested_reviewers: [], draft: false,
        head: { label: `${headOwner}:${item.source}`, ref: item.source, sha: item.sha, user: { login: headOwner }, repo: repo(headOwner) },
        base: { label: `${owner}:${item.target}`, ref: item.target, sha: headOf(repository, item.target), user: { login: owner }, repo: repo(owner) },
        author_association: 'COLLABORATOR', auto_merge: null, active_lock_reason: null,
      };
    },
    renderComment: (repository, comment) => ({
      id: comment.id, node_id: `IC_${comment.id}`, url: `https://api.${repository.host}/repos/${repository.name}/issues/comments/${comment.id}`,
      html_url: `https://${repository.host}/${repository.name}/pull/${comment.number}#issuecomment-${comment.id}`, body: comment.body,
      user: { login: 'person', id: 7, type: 'User' }, created_at: comment.createdAt, updated_at: comment.createdAt, author_association: 'COLLABORATOR',
    }),
    route(repository, method, rest, url, body) {
      const [owner] = repository.name.split('/');
      const comments = /^\/issues\/(\d+)\/comments$/.exec(rest);
      const paging = paged(url, 'per_page', 30, 100);
      if (rest === '/pulls' && method === 'GET') {
        const query = url.searchParams;
        const state = query.get('state') ?? 'open';
        const items = repository.pullRequests.map((item) => this.render(repository, item)).reverse()
          .filter((item) => state === 'all' || item.state === state)
          // Documented as "user:ref-name"; another form filters nothing on the real host.
          .filter((item) => !query.get('head')?.includes(':') || item.head.label === query.get('head'))
          .filter((item) => !query.get('base') || item.base.ref === query.get('base'));
        return { status: 200, body: slice(items, paging), headers: nextLink(url, items, paging) };
      }
      if (rest === '/pulls' && method === 'POST') {
        const head = String(body?.head ?? '').replace(`${owner}:`, '');
        if (!body?.title) return this.invalid([{ resource: 'PullRequest', code: 'missing_field', field: 'title' }]);
        if (!hasBranch(repository, head)) return this.invalid([{ resource: 'PullRequest', field: 'head', code: 'invalid' }]);
        if (!hasBranch(repository, body.base)) return this.invalid([{ resource: 'PullRequest', field: 'base', code: 'invalid' }]);
        if (openTwin(repository, head, body.base)) {
          return this.invalid([{ resource: 'PullRequest', code: 'custom', message: `A pull request already exists for ${owner}:${head}.` }]);
        }
        return { status: 201, body: this.render(repository, add(repository, { title: body.title, body: body.body, source: head, target: body.base, by: 'token-owner' })) };
      }
      if (comments && repository.pullRequests.some((item) => item.number === Number(comments[1]))) {
        const number = Number(comments[1]);
        if (method === 'GET') {
          const items = repository.comments.filter((comment) => comment.number === number).map((comment) => this.renderComment(repository, comment));
          return { status: 200, body: slice(items, paging), headers: nextLink(url, items, paging) };
        }
        if (method === 'POST') {
          return body?.body ? { status: 201, body: this.renderComment(repository, addComment(repository, number, body.body)) }
            : this.invalid([{ resource: 'IssueComment', code: 'missing_field', field: 'body' }]);
        }
      }
      return this.notFound;
    },
  };

  // ---- GitLab ----

  const gitlab = {
    path: /^\/api\/v4\/projects\/([^/]+)(\/.*)$/,
    // Both forms are documented; the first is the one for access tokens.
    authorized: (request) => request.headers['private-token'] === token || request.headers.authorization === `Bearer ${token}`,
    unauthorized: { status: 401, body: { message: '401 Unauthorized' } },
    forbidden: { status: 403, body: { error: 'insufficient_scope', error_description: 'The request requires higher privileges than provided by the access token.', scope: 'api' } },
    notFound: { status: 404, body: { message: '404 Project Not Found' } },
    render(repository, item) {
      const author = { id: 7, username: item.by, name: item.by, state: 'active', locked: false, avatar_url: null, web_url: `https://${repository.host}/${item.by}` };
      return {
        id: 5000 + item.number, iid: item.number, project_id: repository.number, title: item.title, description: item.body,
        state: { open: 'opened', closed: 'closed', merged: 'merged' }[item.state], imported: false, imported_from: 'none',
        created_at: item.createdAt, updated_at: item.createdAt, merged_at: item.state === 'merged' ? item.createdAt : null, closed_at: item.state === 'closed' ? item.createdAt : null,
        target_branch: item.target, source_branch: item.source, upvotes: 0, downvotes: 0, author, assignee: null, assignees: [], reviewers: [],
        source_project_id: item.fork ? 9999 : repository.number, target_project_id: repository.number, labels: [], draft: false, work_in_progress: false, milestone: null,
        merge_when_pipeline_succeeds: false, merge_status: 'can_be_merged', detailed_merge_status: 'mergeable', sha: item.sha, merge_commit_sha: null, squash_commit_sha: null,
        user_notes_count: 0, reference: `!${item.number}`, references: { short: `!${item.number}`, relative: `!${item.number}`, full: `${repository.name}!${item.number}` },
        web_url: `https://${repository.host}/${repository.name}/-/merge_requests/${item.number}`, squash: false, has_conflicts: false,
      };
    },
    renderNote: (repository, comment) => ({
      id: 300 + comment.id, type: null, body: comment.body, author: { id: 7, username: 'person', name: 'person', state: 'active' }, created_at: comment.createdAt, updated_at: comment.createdAt,
      system: false, noteable_id: 5000 + comment.number, noteable_type: 'MergeRequest', project_id: repository.number, noteable_iid: comment.number, resolvable: false,
      confidential: false, internal: false,
    }),
    route(repository, method, rest, url, body) {
      const notes = /^\/merge_requests\/(\d+)\/notes$/.exec(rest);
      const paging = paged(url, 'per_page', 20, 100);
      if (rest === '/merge_requests' && method === 'GET') {
        const query = url.searchParams;
        const state = query.get('state') ?? 'all';
        const items = repository.pullRequests.map((item) => this.render(repository, item)).reverse()
          .filter((item) => state === 'all' || item.state === state)
          .filter((item) => !query.get('source_branch') || item.source_branch === query.get('source_branch'))
          .filter((item) => !query.get('target_branch') || item.target_branch === query.get('target_branch'));
        return { status: 200, body: slice(items, paging), headers: nextLink(url, items, paging) };
      }
      if (rest === '/merge_requests' && method === 'POST') {
        const missing = ['source_branch', 'target_branch', 'title'].filter((name) => !body?.[name]);
        if (missing.length > 0) return { status: 400, body: { error: missing.map((name) => `${name} is missing`).join(', ') } };
        const twin = openTwin(repository, body.source_branch, body.target_branch);
        if (twin) return { status: 409, body: { message: [`Another open merge request already exists for this source branch: !${twin.number}`] } };
        if (!hasBranch(repository, body.source_branch)) return { status: 422, body: { message: { base: ['Source branch does not exist'] } } };
        const made = add(repository, { title: body.title, body: body.description, source: body.source_branch, target: body.target_branch, by: 'token-owner' });
        return { status: 201, body: this.render(repository, made) };
      }
      if (notes && repository.pullRequests.some((item) => item.number === Number(notes[1]))) {
        const number = Number(notes[1]);
        if (method === 'GET') { // newest first by default
          const items = repository.comments.filter((comment) => comment.number === number).map((comment) => this.renderNote(repository, comment)).reverse();
          return { status: 200, body: slice(items, paging), headers: nextLink(url, items, paging) };
        }
        if (method === 'POST') {
          return body?.body ? { status: 201, body: this.renderNote(repository, addComment(repository, number, body.body)) } : { status: 400, body: { error: 'body is missing' } };
        }
      }
      return { status: 404, body: { message: '404 Not found' } };
    },
  };

  // ---- Bitbucket Cloud ----

  const bitbucketError = (status, message) => ({ status, body: { type: 'error', error: { message } } });
  const bitbucket = {
    path: /^\/2\.0\/repositories\/([^/]+\/[^/]+)(\/.*)$/,
    authorized: (request) => request.headers.authorization === `Bearer ${token}`,
    unauthorized: bitbucketError(401, 'Token is invalid, expired, or not supported for this endpoint.'),
    forbidden: bitbucketError(403, 'Your credentials lack one or more required privilege scopes.'),
    notFound: bitbucketError(404, 'Repository not found.'),
    render(repository, item) {
      const api = `https://api.${repository.host}/2.0/repositories/${repository.name}/pullrequests/${item.number}`;
      const web = `https://${repository.host}/${repository.name}/pull-requests/${item.number}`;
      const end = (branch, full, sha) => ({ branch: { name: branch }, commit: { type: 'commit', hash: sha?.slice(0, 12) }, repository: { type: 'repository', full_name: full, name: full.split('/')[1], uuid: `{${full}}` } });
      return {
        type: 'pullrequest', id: item.number, title: item.title, description: item.body, summary: { type: 'rendered', raw: item.body, markup: 'markdown', html: '' },
        rendered: { title: { raw: item.title, markup: 'markdown' }, description: { raw: item.body, markup: 'markdown' } },
        state: { open: 'OPEN', closed: 'DECLINED', merged: 'MERGED' }[item.state], draft: false, author: { type: 'user', display_name: item.by, uuid: '{7}' },
        source: end(item.source, item.fork ? 'somebody-else/fork' : repository.name, item.sha), destination: end(item.target, repository.name, headOf(repository, item.target)),
        merge_commit: null, comment_count: 0, task_count: 0, close_source_branch: false, closed_by: null, reason: '', created_on: item.createdAt, updated_on: item.createdAt,
        reviewers: [], participants: [], links: { self: { href: api }, html: { href: web }, comments: { href: `${api}/comments` }, diff: { href: `${api}/diff` } },
      };
    },
    renderComment: (repository, comment) => ({
      type: 'pullrequest_comment', id: comment.id, created_on: comment.createdAt, updated_on: comment.createdAt,
      content: { type: 'rendered', raw: comment.body, markup: 'markdown', html: '' }, user: { type: 'user', display_name: 'person', uuid: '{7}' }, deleted: false, pending: false,
      pullrequest: { type: 'pullrequest', id: comment.number, title: '' },
      links: { html: { href: `https://${repository.host}/${repository.name}/pull-requests/${comment.number}/_/diff#comment-${comment.id}` } },
    }),
    /** `values`, `pagelen`, `size`, `page` and `next`, which only a page with a successor has. */
    list(url, items, maximum) {
      const asked = Number(url.searchParams.get('pagelen') ?? 10);
      if (!(asked >= 1 && asked <= maximum)) return bitbucketError(400, 'Invalid pagelen');
      const paging = paged(url, 'pagelen', 10, maximum);
      const next = new URL(url);
      next.searchParams.set('page', String(paging.page + 1));
      return { status: 200, body: { values: slice(items, paging), pagelen: paging.size, size: items.length, page: paging.page, ...(paging.page * paging.size < items.length ? { next: next.href } : {}) } };
    },
    route(repository, method, rest, url, body) {
      const comments = /^\/pullrequests\/(\d+)\/comments$/.exec(rest);
      if (rest === '/pullrequests' && method === 'GET') {
        const states = url.searchParams.getAll('state');
        // The part of the filter language that equality on a field needs: `field = "text" AND ...`.
        const conditions = (url.searchParams.get('q') ?? '').split(/\s+AND\s+/i).filter(Boolean).map((part) => /^\s*\(?\s*([\w.]+)\s*=\s*"((?:[^"\\]|\\.)*)"\s*\)?\s*$/.exec(part));
        if (conditions.some((condition) => condition === null)) return bitbucketError(400, 'Invalid query');
        const read = (item, field) => field.split('.').reduce((value, key) => value?.[key], item);
        const items = repository.pullRequests.map((item) => this.render(repository, item)).reverse()
          .filter((item) => (states.length === 0 ? ['OPEN'] : states).includes(item.state))
          .filter((item) => conditions.every(([, field, value]) => read(item, field) === value.replace(/\\(.)/g, '$1')));
        return this.list(url, items, 50);
      }
      if (rest === '/pullrequests' && method === 'POST') {
        const source = body?.source?.branch?.name;
        const target = body?.destination?.branch?.name ?? 'main';
        if (!body?.title || !hasBranch(repository, source) || !hasBranch(repository, target)) return bitbucketError(400, 'Bad request');
        const twin = openTwin(repository, source, target);
        if (twin) return bitbucketError(400, 'There is already an open pull request for this source and destination.');
        return { status: 201, body: this.render(repository, add(repository, { title: body.title, body: body.description, source, target, by: 'token-owner' })) };
      }
      if (comments && repository.pullRequests.some((item) => item.number === Number(comments[1]))) {
        const number = Number(comments[1]);
        if (method === 'GET') return this.list(url, repository.comments.filter((comment) => comment.number === number).map((comment) => this.renderComment(repository, comment)), 100);
        if (method === 'POST') {
          return body?.content?.raw ? { status: 201, body: this.renderComment(repository, addComment(repository, number, body.content.raw)) } : bitbucketError(400, 'content is required');
        }
      }
      return this.notFound;
    },
  };

  const vendors = { github, gitlab, bitbucket };

  return {
    addPullRequest: (repository, input) => vendors[repository.vendor].render(repository, add(repository, input)),

    find(vendor, webHost, url) {
      const match = vendors[vendor].path.exec(url.pathname);
      const repository = match && repositories.get(`${webHost}/${decodeURIComponent(match[1])}`);
      return repository ? { repository, rest: match[2] } : null;
    },

    authorization: (vendor, request) => (vendors[vendor].authorized(request) ? 'valid'
      : request.headers.authorization || request.headers['private-token'] ? 'invalid' : 'none'),

    answer(vendor, target, request, url, body) {
      const api = vendors[vendor];
      if (vendor === 'github' && !request.headers['user-agent']) return { status: 403, body: { message: 'Request forbidden by administrative rules.' } };
      if (!api.authorized(request) || target && !target.repository.permissions.token) return api.unauthorized;
      if (!target) return api.notFound;
      const { repository, rest } = target;
      if (!repository.permissions.pullRequests) return api.forbidden;
      const failure = repository.apiFailure;
      if (failure && (!failure.method || failure.method === request.method)) {
        if (failure.times !== undefined && --failure.times <= 0) repository.apiFailure = null;
        return { status: failure.status, body: failure.body ?? { message: 'Set by the test' }, headers: failure.headers };
      }
      return api.route(repository, request.method, rest, url, body);
    },
  };
}
