# F8 reproduction (lead, phase 2) - "an implementer stage that ends 'stopped' after retrying"

Stack: `main` @ cd4b7a1 code, e2e override + `--profile ai`, Ollama `qwen2.5:3b` on CPU (`Ai__Ollama__RequestTimeoutSeconds`
300), fixture `octocat/Spoon-Knife` (C17; `index.html` 375 B, `styles.css` 273 B, `README.md` 789 B), throwaway projects. Driver:
a temporary Playwright API spec (not committed). The Debug rerun used a temporary compose override on the Worker only
(`Logging__LogLevel__TaskPilot=Debug`, Development), removed afterwards. 2026-12-07 UTC.

## Result: REPRODUCED

| Sample | Model | Run | Stages | Tokens | Latency | Task after | Patch |
|---|---|---|---|---|---|---|---|
| stub `[stub:pipeline-bad-edit]` (Hello-World) | stub | **Escalated Blocked**, "The model output was invalid after 3 attempts." | Planner:Pass | 600 | 5.3 s | Doing, **blocked**, agent kept | - |
| S index.html paragraph text | qwen2.5:3b | Succeeded | P:Pass, I:Pass, R:Bounce, I:Pass, R:Bounce, I:Pass, R:Pass | 18 899 | 191.6 s | Review | 12 lines |
| M styles.css p rule (24px + color) | qwen2.5:3b | **Escalated Blocked**, same reason | Planner:Pass (implementer attempts not recorded as a stage) | 7 841 | 65.6 s | Doing, **blocked**, agent kept | - |
| L footer in index.html + #footer rule | qwen2.5:3b | **Escalated Blocked**, same reason | Planner:Pass | 8 992 | 141.3 s | Doing, **blocked**, agent kept | - |
| M again, Debug logs | qwen2.5:3b | Succeeded (implementer attempt 1 rejected, attempt 2 valid) | P:Pass, I:Pass, R:Bounce, I:Pass, R:Bounce, I:Pass, R:Pass | 16 487 | 131.0 s | Review | 10 lines |

What "stopped" is in the UI: **an Escalated run (kind Blocked) with the task left in Doing, flagged blocked, still assigned to the
agent**. The panel shows only the generic reason "The model output was invalid after 3 attempts."; the stage list shows only
`Planner: Pass` (the failed implementer attempts are not a recorded stage), so it looks like the pipeline stopped after planning.
There is no way to continue except a human clearing the block and handing over again (no retry). No run stayed Running or Queued;
no Ollama timeout occurred (per-call latency 4.8-63.4 s, all under 300 s); no token budget was hit.

Per-attempt evidence (Information log, `LoggerAgentRunLog`): M run 68991f47 implementer calls 1-3: tokens in 1923/1955/1984, out
119/48/118, latency 24.0/4.8/11.9 s, outcome ValidationFailed x3. L run efd1dbbb: in 2156/2188/2219, out 215/192/274, latency
63.4/23.0/28.4 s, ValidationFailed x3.

Debug rerun (run f545c526), implementer call 1 output:

```
{"edits":[{"path":"styles.css","kind":"modify","search":"font: 30px Monaco","replace":"font: 24px Monaco","content":null},
          {"path":"styles.css","kind":"modify","search":"color: #333333;","replace":"color: #333333;\nfont: 24px Monaco", ...}]}
```

Feedback appended to the retry: `Your previous answer was rejected: edit 2 (styles.css): the search text was not found Answer
again with only a JSON object that matches the requested schema.` Attempt 2 (`search "font: 30px"`, `replace "font: 24px; color:
#333333;"`) passed.

## Root causes (in order of evidence)

1. **Edit contract too hard for a 3B model, no corrective feedback.** The model writes a `modify` whose `search` is text that is
   not in the file (here the text it wants to add; in the stub, a wrong line). The feedback names the edit and the rule but gives
   no hint of what IS in the file (no closest lines, no line numbers in the file section), so the model repeats the mistake; three
   rejections end the run. Fix: C13/C14 (tolerant matching, numbered file sections, closest-lines feedback) and C12 (ReplaceFile
   for small files such as these 273-789 B files: the model only has to write the whole new file).
2. **Invisible reason.** The terminal reason is generic and the rejected attempts leave no trace in the run (F8a): C15
   `failureDetail` (`Edit #2 (styles.css): SearchNotFound`) and the panel showing escalation kind + detail + Retry (F4).
3. **No way forward after an escalation.** Retry (F4, C10) clears the agent-set block and runs a fresh run.
4. Model quality (G6 data, not a defect): the reviewer bounced a correct CSS change twice ("does not remove the original font
   declaration") and quoted the golden example's `src/Footer.tsx` comment in its prompt echo; budgets were never near the limit
   (max 18.9k tokens of 50k), so C16 changes no budget value (WS2 may still lower the implementer `MaxOutputTokens` only with
   evidence). Timeouts did not occur on this host; C16's `ImplementerTimeoutSeconds` is defensive.

## F6 live (same session)

Ollama analyst run Running, human moved the task ToDo -> Doing during the call: run Succeeded, **round 1 Open with 1 question on a
Doing task**. Same root cause as `lead-repro-f6.md` S1/S4.
