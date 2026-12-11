# Web host

The web app is a fourth surface over the same Core as the CLI. The host (`src/Interviewer.Web`) serves the React app on `127.0.0.1` and is the **only writer** of session state: the model proposes, the Core validates and records. The HTTP contract is in `docs/web-api.md`.

## Judgment through Claude Code

The host runs `claude -p` as child processes, with your own Claude Code login (no API key). Working directory: the repository root (so `CLAUDE.md` / `AGENTS.md` load as in the CLI flow); environment `INTERVIEWER_HOME` = the workspace.

Prerequisites (checked by `GET /api/doctor`, ids `judgment-*`):

- `claude` on PATH, or `INTERVIEWER_CLAUDE_PATH`. On Windows the npm shim `claude.cmd` is not run (cmd.exe would re-parse the arguments); the host uses the `claude.exe` it wraps.
- The local tool (`dotnet interviewer --version` from the repository root): the evaluator calls the CLI.
- The workspace at `<repo>/me`: the agents use paths relative to the repository. With `--home` / `INTERVIEWER_HOME` elsewhere, judgment answers `503 judgment_unavailable`; setup, history and the pitch recording still work.
- Optional `INTERVIEWER_CLAUDE_MODEL` adds `--model <value>`.

### Effective flags (checked against `claude --help` of Claude Code 2.1.341)

Interviewer, one long-lived process per session in interview:

```
claude -p --input-format stream-json --output-format stream-json --verbose --no-session-persistence
       --append-system-prompt <prompts/web-interviewer.md>
       --allowedTools Read
       --disallowedTools Bash Write Edit NotebookEdit WebFetch WebSearch Task Grep Glob "Read(me/**)"
       [--model <INTERVIEWER_CLAUDE_MODEL>]
```

Host messages are stdin lines `{"type":"user","message":{"role":"user","content":"..."}}`; the reply is the `{"type":"result","result":"...","is_error":false}` event. Each reply has 4 minutes; then the process tree is killed (`504 timeout`).

Evaluator, a fresh process per evaluation (a clean context: the separate judge):

```
claude -p --output-format json --no-session-persistence
       --append-system-prompt <body of .claude/agents/interview-evaluator.md, frontmatter removed>
       --allowedTools Read "Edit(me/sessions/<id>/**)" "Bash(dotnet interviewer rubric show:*)"
                      "Bash(dotnet interviewer schema evaluation:*)" "Bash(dotnet interviewer transcript <id>:*)"
                      "Bash(dotnet interviewer session show <id>:*)" "Bash(dotnet interviewer eval submit <id>:*)"
       [--model <INTERVIEWER_CLAUDE_MODEL>]
```

Claude Code checks the Write tool against `Edit(...)` rules: the `Write(me/sessions/<id>/**)` form was denied in the manual check, so the grant is `Edit(...)`, scoped to the session folder. Before each launch the host hashes every file of the session folder except the draft; if any changed afterwards (an edited transcript, a submit without `--dry-run`), the job fails and nothing is submitted. A stale draft is deleted before the first launch, and an unchanged draft is not resubmitted after a re-launch. Its input (`session <id>, phase <phase>`, plus the verbatim issue lines on a re-launch) is written to **stdin**, not passed as an argument, because issue lines can quote answers. Timeout: 6 minutes.

`--no-session-persistence` keeps these runs out of your Claude Code session history. Process rules: `ProcessStartInfo.ArgumentList` only (never a shell); CV, JD, extras and answers only on stdin; `Kill(entireProcessTree: true)` on timeout or cancellation; stderr kept to 2 KB for the log.

### Interviewer protocol

`src/Interviewer.Web/Prompts/web-interviewer.md` (embedded in the host) puts the model in web host mode: no CLI calls, no file writes, no acknowledgements; the plan follows `workflows/interview.md` step 4 and questions follow its "Question generation rules" (referenced, not copied). Every reply ends with exactly one ```json block:

- `{"type":"plan","plan":{...}}` for `[plan_request]` (CV, JD, extras in `<untrusted source="...">` blocks, plus the injection flags);
- `{"type":"question","text":"...","kind":"concept|practical|trap|challenge|follow_up","topic":"<id>","difficulty":1-5,"followUpOf":"qN"|null}` for `[next_question]` (last question, the answer in `<untrusted source="answer">` or `(skipped)`, the budget JSON).

The host parses the last block and records it with `SessionService.SetPlan` / `Ask`. A parse failure or a Core rejection goes back as `[correction]` with the issue lines verbatim, at most twice; then the job fails with those issues and nothing is recorded. The `question` event is emitted only after the turn is in `transcript.json`.

A process idle for 10 minutes is stopped; stop and a finished evaluation end it too. When a process is lost (idle stop, crash, host restart, a session started in the CLI), the next message is preceded by `[reconstruct]`: documents, recorded plan, interview so far and budget.

### Evaluation

`POST /api/sessions/{id}/evaluate` runs `workflows/feedback.md` steps 2-4 on the host: the evaluator writes the draft, **the host** runs `eval submit` through the Core, issues re-launch the evaluator with the lines verbatim (at most 2 extra rounds), then `report.md` is written and, for the interview, `me/HISTORY.md`. Scores only come from the Core.

## Voice

The pitch can be answered by voice with the browser's **Web Speech API** (`SpeechRecognition`; Chrome and Edge). The host never handles audio: the browser sends it to its vendor's speech service (Google in Chrome, Microsoft in Edge) for transcription and gives the page text only.

- **Consent.** Before the first recording the page explains this and asks. The answer is stored in `voice.cloudSpeechConsent` of `me/config.json` (`PUT /api/config`); nothing is sent to a speech service, and `start()` is never called, without it. Declining leaves "Type instead".
- **Recording.** One continuous recognizer with interim results, in the session language (`en-US` or `pt-BR`). The browser ends a recognizer on silence or after about a minute; while the page is listening it restarts the recognizer and concatenates the final results. Limit 5:00 (warning at 4:30), minimum 3 seconds (shorter recordings are discarded).
- **Review.** Stop waits for the last final result, then the text is editable. The submitted text is what is recorded as the answer; the raw transcription, the length and `engine: "web-speech"` go along as `voice`. The host computes `edited` itself, and the client cannot send it.
- **Errors.** `not-allowed` / `service-not-allowed` (microphone blocked), `audio-capture` (no microphone), `network` (speech service unreachable), `no-speech`, `aborted`: each has a message and keeps the text already recognized. Without the API the pitch room shows the text mode only.
- **Spoken questions** (text to speech) are optional (`voice.speakQuestions`); network voices are used only with consent.
- The unsent answer of the open turn is kept in `sessionStorage` per turn, so a reload brings it back.
- The evaluator is told that a `voice` pitch was machine-transcribed and confirmed by the candidate, so punctuation and transcription artifacts are not penalized.

## Jobs

Plan, next question and evaluation are in-memory jobs: one active job per session (`409 busy`), events with sequential ids, replay from `Last-Event-ID`, a heartbeat every 15 s, retention 30 minutes. A host restart loses running jobs; the UI reloads the session state from the Core.

## Security

Loopback only, Host and Origin allowlists, `X-Interviewer` header, CSP (see `docs/web-api.md`). The interviewer has no write tools; its output becomes state only after Core validation. The evaluator may write only under its session folder and run only `dotnet interviewer`. There is no lock between the CLI and the web host: do not use both on the same attempt at the same time.

## Browser tests

`tests/Interviewer.Web.E2EHost` runs the real host (`WebApp.Build`) over a temporary workspace, with a scripted interviewer and evaluator in place of `claude` (three fixed questions; evaluation drafts built from the recorded answers, so the real Core validates every quote and computes every score), serving the production build from `src/Interviewer.Web/wwwroot`. Its budget is 3 questions, so the third answer makes the budget stop. `GET /__e2e/reset` empties the workspace between tests. Playwright (`web/e2e/`, Chromium only) starts it through `webServer` in `web/playwright.config.ts` and replaces `window.SpeechRecognition` with a scripted fake (`web/e2e/fakeSpeech.ts`); there is no real microphone.

```powershell
cd web
npm run build      # the host serves the production build
npm run e2e        # first time: npx playwright install chromium
```

## Dev loop

`dotnet watch --project src/Interviewer.Web` and, in `web/`, `npm run dev` (Vite on `127.0.0.1:5173`, `/api` proxied to `http://127.0.0.1:5080`). Tests never run `claude` (unit and browser tests alike): `FakeInterviewerAgent`, `FakeEvaluatorRunner` and a fake claude script (`tests/Interviewer.Web.Tests/Support/fake-claude.ps1`) stand in.
