# Web API

The local web app talks to the host (`src/Interviewer.Web`) over JSON on `127.0.0.1`. Every route lives under `/api`, JSON is camelCase, enums are snake_case, timestamps are ISO 8601 UTC with milliseconds. The host calls the same Core services as the CLI; it never computes a score, a budget or a quote itself.

This page is the contract of the endpoints: the deterministic ones and the judgment jobs (interview plan, next question, stop, evaluate, job status and its event stream).

## Rules for every request

- **Address**: the host listens on `127.0.0.1` only (default port 5080, `--port` 1024-65535). `--urls`, `ASPNETCORE_URLS` and `DOTNET_URLS` are ignored; when one is set the host logs one Information line saying so (the framework may add its own "Overriding address(es)" warning).
- **Host**: only `127.0.0.1:<port>` and `localhost:<port>` are accepted (`400 bad_host` otherwise). This blocks DNS rebinding.
- **State-changing methods** (anything but `GET` and `HEAD`) need an `Origin` of the app itself (`http://127.0.0.1:<port>` or `http://localhost:<port>`; in Development also the Vite server on port 5173) **and** the header `X-Interviewer: 1` (`403 forbidden_origin` otherwise). A `GET` that carries a foreign `Origin` is refused too. No CORS headers are ever sent.
- **Bodies**: JSON up to 512 KB (`413 too_large`), `Content-Type: application/json` (`415 unsupported_media_type`). Malformed JSON, a wrong type or an unknown property is `400 bad_request`, with the offending path in `issues`.
- **Session ids** are validated first (`400 usage` when malformed), then the session must exist (`404 not_found`).
- **Writes** run under a per-session lock (and one workspace lock for config, CV, init and session creation), so two tabs or parallel requests are applied one after the other and the Core guards decide.
- **Headers on every response**: `Content-Security-Policy`, `X-Content-Type-Options: nosniff`, `Referrer-Policy: no-referrer`, `Permissions-Policy`; `Cache-Control: no-store` under `/api`.

## Endpoints

| Route | Does | Response |
|---|---|---|
| `GET /api/health` | Version, workspace path and repository root. | `{version, workspace, repoRoot}` |
| `GET /api/doctor` | The checks of `interviewer doctor`. | `[{id, ok, message, fix}]` |
| `POST /api/workspace/init` | Creates the workspace from the scaffold. | 201 `{created[]}`; already initialized: 409 `blocked` |
| `GET /api/config` | Reads `me/config.json`. | `{schemaVersion, language, budget, scoreWeights, voice}`; no config: 404 |
| `PUT /api/config` | Validates and saves the whole config atomically. | the saved config; rule violations, unknown fields and wrong types: 422 `validation` with `issues[{path, message}]` |
| `GET /api/cv` | The imported CV. | `{meta, text}`; none: 404 |
| `POST /api/cv` | Imports a CV from a `multipart/form-data` upload, field `file` (PDF, DOCX, TXT, MD; up to 20 MB). | `{meta, hits[], tooShort}`; unsupported extension: 400 `usage`; too big: 413; text too short: 422 and nothing is overwritten |
| `POST /api/cv/text` | Imports a CV from pasted text `{text}`. | same as upload |
| `GET /api/sessions` | All attempts, oldest first. | `[{id, label, phase, createdAt, scores}]` |
| `GET /api/sessions/current` | The most recent unfinished attempt. | `{session, budget}`; none: 204 |
| `POST /api/sessions` | Starts an attempt. Body `{label?, force}` (optional). | 201 `{session, budget}`; an unfinished one exists: 409 `unfinished_session` with `sessionId` |
| `GET /api/sessions/{id}` | One attempt with its budget. | `{session, budget}` |
| `POST /api/sessions/{id}/pause` | Stops the clock. | `{session}` |
| `POST /api/sessions/{id}/resume` | Restarts it (a gap of 5 minutes or more becomes a pause). | `{session}` |
| `POST /api/sessions/{id}/abandon` | Drops the attempt. | `{session}` |
| `PUT /api/sessions/{id}/jd` | Saves the job description `{text}` (accepted once the pitch is evaluated, until the first interview question). | `{chars, short, hits[]}`; a short JD or an injection hit is a field, not an error |
| `PUT /api/sessions/{id}/extras` | Saves the optional extras `{text}` (before the first interview question). | `{chars, short, hits[]}`; after `q1`: 409 |
| `GET /api/sessions/{id}/transcript` | The turns; optional `?phase=pitch\|interview`. | `[turn]` |
| `GET /api/sessions/{id}/plan` | The topic plan. | the plan once the session is `done`; before: 403 `plan_hidden` |
| `POST /api/sessions/{id}/pitch/question` | Records the pitch question in the session language. Idempotent: if `p1` exists it is returned. | 201 `{turn}` (200 when it already existed) |
| `POST /api/sessions/{id}/turns/{turnId}/answer` | Records the answer verbatim, or skips an interview turn. Body `{text?, skip, voice?}`. | `{turn, words, seconds, budget}`; `budget.verdict = stop` means the interview is over (200, not an error) |
| `GET /api/sessions/{id}/evaluation/{phase}` | A stored evaluation (`pitch` or `interview`). | `{evaluation, score, criteria}`; not evaluated: 404 |
| `GET /api/sessions/{id}/report` | Renders `report.md` from the stored evaluations, **(re)writes it** to the session folder (as `interviewer report` does, so it is never stale) and returns it. A `GET` with a side effect: idempotent, and the content only depends on the stored evaluations. | `{path, content}`; no evaluation yet: 409 |
| `GET /api/history` | The attempts with scores and trends; read only (never writes `me/HISTORY.md`). | `{entries[], trends, unreadable[]}` |
| `GET /api/rubric` | The scoring rubric; optional `?phase=pitch\|interview`. | the rubric, or `{version, scale, phase, criteria[]}` |
| `POST /api/sessions/{id}/interview/plan` | Job: the interviewer proposes the hidden topic plan; the host records it with the Core (phase `interview`, before `q1`). | 202 `{jobId}`; events `status`, `plan {topicsCount}` (never the topics) |
| `POST /api/sessions/{id}/interview/next` | Job: the interviewer proposes the next question; the host records it with the Core, then emits it. | 202 `{jobId}`; open turn, no plan, paused or `verdict = stop`: 409 before any job; events `status`, `question {turn, number, max}` |
| `POST /api/sessions/{id}/interview/stop` | Skips the open interview question (if any) and ends the interviewer process. | `{budget}` |
| `POST /api/sessions/{id}/evaluate` | Job: evaluator draft, host `eval submit`, up to 2 re-launches with the issue lines, then `report.md` (and `me/HISTORY.md` for the interview). Body `{phase}`. | 202 `{jobId}`; Core guards (open turn, wrong phase, already evaluated): 409 before any job; events `status`, `result {phase, score, combined}` |
| `GET /api/jobs/{jobId}` | Snapshot of a job. | `{id, sessionId, kind, state, createdAt, finishedAt, events[]}`; unknown or expired: 404 |
| `GET /api/jobs/{jobId}/events` | The job as Server-Sent Events. | `text/event-stream`; unknown or expired: 404 |

### Answer body and voice

`text` is recorded exactly as sent (line endings normalized, outer whitespace trimmed). `skip` is for interview questions only: the pitch cannot be skipped (409), and `text` together with `skip` is 400.

A spoken pitch is transcribed by the browser; the host never receives audio. The client then sends the text the candidate confirmed in `text` and what the browser recognized in `voice`:

```json
{ "text": "…", "voice": { "rawTranscript": "…", "audioSeconds": 42, "engine": "web-speech" } }
```

- `voice` is only valid for the pitch (`p1`; other turns: 409), not with `skip` (400).
- `rawTranscript` must not be empty and is at most 20,000 characters; `audioSeconds` is 1 to 300; `engine` must be `web-speech` (409 otherwise).
- The client must **not** send `edited`: the Core computes it by comparing the stored `rawTranscript` with the stored answer, and an unknown property is `400 bad_request`.
- The stored turn then carries `voice: {rawTranscript, audioSeconds, engine, edited}`. Typed turns have no `voice` property.

### Shapes worth knowing

- `session`, `turn` and `evaluation` are the Core's own records (`docs/ARCHITECTURE.md`, `schemas/`).
- `budget` is the Core's budget status (the `interviewer budget --json` fields) **without the hidden plan**: `uncoveredTopics` (plan topic ids) and `kindCounts` are absent from every response until the session is `done`, in line with `plan_hidden`. Once it is done they are present and match what `GET /plan` already shows, for the feedback screen. An abandoned session never shows them (its plan stays hidden). The host's judgment layer reads the full status from the Core service in process, not over HTTP.
- A transcript turn carries `topic`, `kind` and `difficulty` (the Core's record). The API returns them as stored; the interview room must not render them while the interview runs.
- `score` of an evaluation is the Core's breakdown: `{total, criteria: [{id, weight, score, points}]}`. `criteria` next to it names each criterion in the session language: `[{id, name, weight}]`.
- A history entry adds, to the Core's fields, `minQuestions` and `overallDelta`, `pitchDelta`, `interviewDelta` (the change against the last earlier score, `null` when there is none). `trends` holds the scores in order as `[{id, value}]` for `overall`, `pitch` and `interview`.

### Jobs and events

Judgment (plan, next question, evaluation) runs as a background job; the route answers `202 {jobId}` at once. One job per session at a time: another one is `409 busy`. Judgment needs `claude`, the local tool and the workspace at `<repo>/me` (see `docs/web.md`); otherwise these routes answer `503 judgment_unavailable` and the rest of the app keeps working.

`GET /api/jobs/{jobId}/events` streams `id:`, `event:` and one-line JSON `data:`. A reconnect with `Last-Event-ID` (or `?lastEventId=`) gets only the events after it. A `: ping` comment is sent after 15 s of silence; the stream ends when the job ends. Finished jobs are kept for 30 minutes, then 404 (reload the state from the session routes).

| Event | Data |
|---|---|
| `status` | `{stage, message}`; `stage` is `planning`, `thinking`, `correcting`, `evaluating`, `validating`, `retrying` or `reporting` |
| `plan` | `{topicsCount}` |
| `question` | `{turn, number, max}`, sent only after the turn is in `transcript.json` |
| `result` | `{phase, score, combined}` (the Core's numbers) |
| `error` | `{code, detail, issues[]}`: the job failed (`validation` when the model's proposal was still rejected after 2 corrections, `timeout`, `judgment_unavailable`...) |

Question tokens are never streamed: a question exists for the browser only once it is recorded.

## Errors

Every error is Problem Details (RFC 9457), `Content-Type: application/problem+json`:

```json
{ "type": "urn:ai-interviewer:problem:validation", "title": "Unprocessable Content", "status": 422,
  "detail": "…", "code": "validation", "exitCode": 4, "issues": [{ "path": "budget.totalMinutes", "message": "…" }] }
```

`exitCode` is the code the CLI would exit with for the same failure. `sessionId` is present for `unfinished_session` and `plan_hidden`.

| Cause | HTTP | `code` |
|---|---|---|
| Usage error: bad argument, malformed session id, unsupported format (exit 2) | 400 | `usage` |
| A guard or phase rule failed, with no `issues` (exit 4): extras after the first interview question, answering a turn twice, an empty answer, a workspace that is not initialized... | 409 | `blocked` |
| Validation failed, with `issues` (`PUT /config`; a CV with too little text, upload or pasted) (exit 4) | 422 | `validation` |
| Needs a human look (exit 3) | 409 | `review` |
| An unfinished attempt exists | 409 | `unfinished_session` |
| The plan is requested before the session is done (always 403, also when there is no plan yet) | 403 | `plan_hidden` |
| Session, config, CV, evaluation or endpoint does not exist | 404 | `not_found` |
| The workspace cannot be read or written (exit 1); the Core's message includes the path | 500 | `workspace_error` |
| Unexpected failure (details only in the host log) | 500 | `internal_error` |
| Body larger than the limit | 413 | `too_large` |
| Wrong `Content-Type` (JSON routes), or a CV upload that is not `multipart/form-data` | 415 | `unsupported_media_type` |
| Malformed JSON, wrong type, unknown property, missing upload field | 400 | `bad_request` |
| Host header not allowed | 400 | `bad_host` |
| Origin or `X-Interviewer` header not allowed | 403 | `forbidden_origin` |
| Another job is running for the session | 409 | `busy` |
| `claude` missing, or the workspace is not `<repo>/me` | 503 | `judgment_unavailable` |
| The interviewer or the evaluator did not answer in time (its process tree is killed) | 504 | `timeout` |
