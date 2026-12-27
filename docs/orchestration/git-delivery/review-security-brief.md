# Cross-review A: security (agent: Claude Code, read-only)

Read `shared-rules.md`, `contract.md`, ADRs 0164 to 0168 and the reports of the workers. Review the difference between `51fc462` and this branch. You change nothing except `review-security.md`. Do not
trust the reports. Try each attack with a throwaway test or script (deleted before you commit) against a loopback server; never a real Git service. Do not touch the running compose stack.

Can any input make TaskPilot do one of these? Inputs: task title and text, model output (paths, edits, plan, notes), branch name, repository URL, answer of a Git server or an API, configuration, a user
without rights on the project, an old or repeated broker message.

- (a) Write to the default branch or to any other ref; force; delete; tag; send more than one command. Include odd names: `refs/heads/main`, case variants, Unicode look-alikes, a default branch changed meanwhile.
- (b) Reach a blocked address or another host, through DNS, redirects, URL parsing, an API base address, or a pull request URL.
- (c) Send the token to another host, or leak it to logs, database, messages, activity, API answers, pull request text, exception texts, process arguments, `.git/config` or files left behind.
- (d) Change CI files, or a file through a symlink, submodule, case trick, `.git` path, or Unicode normalisation that a host treats as a CI path.
- (e) Use `Git__TestHosts` outside Development, or weaken any check for a host that is not in it. Look at the default environment of the images and of `.env.example`.
- (f) Pull request content: mentions, closing keywords, hidden text, HTML, links that look like something else; text of one project reaching another.
- (g) Turn agent push on without the right, or keep it on after a change of address or token.
- (h) Exhaust memory, disk or the queue: large answers, many refs, slow servers, leftover workspaces.

`review-security.md`: a verdict per letter with evidence, then findings: id (SA-n), severity (blocker, major, minor, note), file and line, concrete scenario, how you verified it, smallest fix. No style remarks. Say
what you did not check. Commit on your own branch, never push, report worker_done with the count per severity.
