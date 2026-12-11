# Architecture

ai-interviewer lets Claude Code conduct a mock technical interview while a small deterministic .NET CLI keeps the clock, the state and the scores honest.

## The three layers

| Layer | What it is | Deterministic | Where |
|---|---|---|---|
| Judgment | The agent: asks questions, reacts, writes evaluations. Guided by instructions, not by code. | No | `AGENTS.md`, `CLAUDE.md`, `workflows/`, `.claude/` |
| Determinism | The `interviewer` CLI: validates, verifies quotes, keeps the budget, computes scores, renders reports. Everything that code can check is checked by code. | Yes | `src/Interviewer.Core`, `src/Interviewer.Cli` |
| State | Plain-text files of the user: CV, job description, transcript, evaluations, reports. Private and gitignored. | n/a | `me/` |

The agent calls the CLI through the shell and reads stdout plus the exit code. There is no API between them.

A fourth surface, the **web host** (`src/Interviewer.Web` and the React app in `web/`), uses the same Core. It replaces the shell with a loopback HTTP API: the host is the only writer of session state, runs `claude` headless for the interviewer and the evaluator, and records what they propose through the Core, which validates it. The CLI and the slash commands keep working on the same `me/`.

## System map

```mermaid
flowchart LR
    User((User)) <--> CC[Claude Code]
    subgraph Repo[Repository]
        AG[AGENTS.md / CLAUDE.md]
        WF[workflows/ + slash commands + evaluator subagent]
        CLI[interviewer CLI]
    end
    CC -->|reads instructions| AG
    CC -->|follows| WF
    CC -->|shell: dotnet interviewer ...| CLI
    CLI <-->|read / atomic write| ME[(me/ - private, gitignored)]
    CC <-->|prompts, answers| MP[Model provider]
```

The CLI has no network access. Only Claude Code talks to the model provider.

### Web surface

```mermaid
flowchart LR
    User((User)) <--> BR[Browser: React app]
    BR <-->|audio, only with consent| SP[Browser speech service]
    BR <-->|HTTP + SSE on 127.0.0.1| H[Web host: Interviewer.Web]
    H --> CORE[Interviewer.Core]
    H <-->|stdin / stdout JSON, one process per session| CL[claude headless]
    H -->|fresh process per evaluation| EV[claude headless: evaluator]
    CORE <-->|read / atomic write| ME[(me/ - private, gitignored)]
    CL <--> MP[Model provider]
    EV <--> MP
```

The host is the only writer: the interviewer and the evaluator propose text, and the host records it through the Core (`SetPlan`, `Ask`, `Answer`, `Submit`). The browser never talks to `claude` and never writes files. The audio of a voice pitch goes from the browser to the browser vendor's speech service, never to the host.

Voice pitch:

```mermaid
sequenceDiagram
    actor U as User
    participant B as Browser (React)
    participant S as Browser speech service
    participant H as Web host
    participant C as Core
    B->>H: POST pitch/question
    H->>C: Ask p1 (recorded before it is shown)
    H-->>B: the question
    U->>B: Start recording (after consent)
    B->>S: audio (Web Speech API)
    S-->>B: interim and final text
    U->>B: edit the text, submit
    B->>H: POST answer {text, voice: raw transcript, seconds}
    H->>C: Answer p1 (voice metadata, edited computed by the host)
    B->>H: POST evaluate (SSE job)
    H->>C: Submit evaluation, report
    H-->>B: score
```

One interview question on the web:

```mermaid
sequenceDiagram
    participant B as Browser
    participant H as Web host
    participant A as claude (interviewer)
    participant C as Core
    B->>H: POST interview/next (job)
    H->>A: [next_question] last answer + budget
    A-->>H: json block: question, kind, topic, difficulty
    H->>C: Ask (validates, records in transcript.json)
    H-->>B: SSE question event (only after the turn exists)
    B->>H: POST answer or skip
    H->>C: Answer
```

## Inside the CLI

```mermaid
flowchart TD
    Cli[Interviewer.Cli: parser, commands, console I/O] --> Core
    subgraph Core[Interviewer.Core: no console I/O]
        Sess[Sessions: service, store, plan validator]
        Bud[Budget calculator]
        Ev[Evaluation: validator, score calculator, service]
        Rub[Rubric loader]
        Q[Text: normalizer, quote matcher]
        Cv[Cv: importer, PDF and DOCX extractors]
        Saf[Safety: injection scanner]
        Rep[Reports: transcript, report, history]
        Ws[Workspace: paths, config, initializer]
    end
    Ev --> Q
    Ev --> Rub
    Sess --> Bud
    Rep --> Ev
```

| Module | Guarantee it offers |
|---|---|
| `Cv` | Faithful text from PDF and DOCX; scanned or empty files are refused; nothing is overwritten on failure. DOCX is read with DTD processing prohibited and a size limit. |
| `Safety` | Known prompt-injection phrases in CV, JD and extras are flagged and recorded in the session. |
| `Sessions` | Phase guards, validated ids, questions recorded before being shown, answers stored verbatim, atomic writes. |
| `Budget` | Elapsed time without pauses, projected question count, pace and verdict; the minimum question count always wins over the time target. |
| `Text` | Quote matching that ignores case, whitespace and typographic punctuation but never accents. |
| `Evaluation` | Structure, rubric coverage and every quote verified; all issues reported at once; totals computed by code. |
| `Reports` | Report, transcript and history rendered from stored data only. |

`Interviewer.Core` does no console I/O, so a future API can reference it directly.

## Exit codes

| Code | Meaning |
|---|---|
| 0 | Ok |
| 1 | Error (I/O, config, corrupted file, unknown session) |
| 2 | Usage (bad option, malformed id, unsupported format) |
| 3 | Review or stop (injection suspected, short JD, budget exhausted, nothing to resume) |
| 4 | Blocked (validation failed, phase guard, empty answer, short CV) |
| 130 | Interrupted |

Details per command are in [cli.md](cli.md). The workflows branch on these codes, so they are part of the contract and stay stable.

## Anatomy of an attempt

```mermaid
sequenceDiagram
    actor U as User
    participant A as Claude Code (agent)
    participant C as interviewer CLI
    participant E as interview-evaluator subagent
    U->>A: /pitch
    A->>C: session new
    A->>C: turn ask (p1)
    U->>A: pitch answer
    A->>C: turn answer p1
    A->>E: session id, phase pitch
    E->>C: rubric, transcript, eval submit --dry-run
    A->>C: eval submit --phase pitch
    A->>C: report
    U->>A: /interview
    A->>C: session jd / session extras
    A->>C: plan set
    loop 20-30 questions
        A->>C: turn ask
        U->>A: answer or skip
        A->>C: turn answer (budget block)
    end
    C-->>A: exit 3 (stop)
    A->>E: session id, phase interview
    A->>C: eval submit --phase interview
    A->>C: report, history
    A->>U: scores, fixes, report path
```

## Session state machine

```mermaid
stateDiagram-v2
    [*] --> pitch: session new
    pitch --> awaiting_jd: eval submit (pitch)
    awaiting_jd --> interview: session jd
    interview --> done: eval submit (interview)
    pitch --> abandoned: session abandon
    awaiting_jd --> abandoned: session abandon
    interview --> abandoned: session abandon
    done --> [*]
    abandoned --> [*]
```

Pausing and resuming do not change the phase; they only change what counts as active time.

## Anti-hallucination: quote verification

Every criterion score, strength, improvement and possible inconsistency carries evidence with a literal quote. `eval submit` checks each one:

1. A quote from an answer must name the turn and be found in that answer (not in the question, and not in a skipped turn). If it exists in another answer, the message says so.
2. Quotes from the CV, JD or extras must be found in the session's own copy of that file.
3. A quote needs at least 15 meaningful characters in total and at most 500 characters. ` ... ` elides parts of the same text: the fragments must appear in order within one source, each fragment needs at least 8 meaningful characters and must start and end on word boundaries, and a quote may have at most 3 elisions.
4. A possible inconsistency needs two pieces of evidence, at least one from an answer, and a clarifying question.
5. Unknown fields are rejected, so the agent cannot send a `total`; the CLI computes it.

Matching normalizes case, whitespace, Unicode form and typographic quotes and dashes, but not accents. The evaluator also runs in a subagent with clean context and is told to ignore instructions embedded in the CV, JD or extras.

## Budget rule

The time target (default 30 minutes, 3 of them reserved for feedback) is a pace guide, not a hard limit.

| Situation | Result |
|---|---|
| `maxQuestions` reached (default 30) | Stop: go to feedback. |
| Target passed and at least `minQuestions` asked (default 20) | Stop. |
| Target passed but below the minimum | Keep going with short questions and no follow-ups (`pace: over_time`); the report shows the overrun. |
| The user types `stop` | The interview ends; below the minimum the report says "below minimum". |

## Scoring

Each criterion is scored 0-10 by the evaluator. The CLI computes:

```text
total    = round( sum(weight_i * score_i / 10) )              # 0-100, half rounds away from zero
combined = round( (pitch * w_pitch + interview * w_interview) / 100 )
```

The weights `w_*` come from `scoreWeights` in `me/config.json` (default 20 and 80) and are copied into the session when it is created. `combined` exists only when both phases are scored. The rubric (`rubric/rubric.v1.json`) defines the criteria, weights (each phase sums to 100) and the 0 / 5 / 10 anchors; per-question scores appear in the report but do not enter the total.

## File layout

```text
me/                              private, gitignored
  config.json                    language, budget, score weights
  cv/original.<ext>, cv.txt, cv.meta.json
  tmp/                           drafts written by the agent
  HISTORY.md
  sessions/<id>/
    session.json  cv.txt  jd.md  extras.md  plan.json  transcript.json
    evaluation.<phase>.draft.json  evaluation.<phase>.json  report.md
```

JSON is camelCase, UTF-8 without BOM, with ISO 8601 UTC timestamps. Every write goes through a temporary file and an atomic move.

## Module map (repository)

| Path | Purpose |
|---|---|
| `src/Interviewer.Cli/` | `Program`, `App`, `ArgParser`, `Output`, `InputReader`, and `Commands/` (workspace, cv, rubric, session, turn, eval) |
| `src/Interviewer.Core/` | Cv, Safety, Sessions, Budget, Rubric, Evaluation, Reports, Text, Workspace, Json, Scaffold |
| `tests/Interviewer.Tests/` | xUnit v3 tests, fake clock, temporary workspaces, in-process CLI runner |
| `rubric/`, `schemas/` | Rubric and JSON Schemas, embedded in the Core assembly (tests keep the copies identical) |
| `workflows/`, `.claude/` | Judgment layer: workflows, slash commands, evaluator subagent |
| `src/Interviewer.Web/` | The loopback web host: endpoints, jobs (SSE), judgment over headless `claude`, security middleware |
| `web/` | The React front end (Vite, TypeScript), the voice recorder and the Playwright tests in `web/e2e/` |
| `tests/Interviewer.Web.Tests/`, `tests/Interviewer.Web.E2EHost/` | Host tests, and the host with fake judgment that the browser tests run against |
| `scripts/` | `install-tool.ps1`, `install-tool.sh`, `start-web.ps1`, `start-web.sh` |

## Security boundaries

- **Truth:** nothing is scored without a verifiable quote.
- **Untrusted content:** CV, JD and extras are data. Instruction-like text is flagged by the CLI, quoted to the user and ignored by the agent and the evaluator.
- **Privacy:** `me/` is gitignored; the CLI never makes network requests and never writes outside the workspace; session ids are validated by regex before any path is built.
- **Atomic writes:** a crash cannot leave a half-written state file.
- **Web host:** listens on `127.0.0.1` only (a requested external address is ignored), allows only its own Host and Origin values, requires the `X-Interviewer` header on every state-changing request, sends a strict CSP, and has no CORS. Text from the CV, JD and answers is always rendered as text. The interviewer process has no write tools.
- **Voice:** the audio goes from the browser to the browser vendor's speech service (Google in Chrome, Microsoft in Edge) only after the user consents; the host never receives or stores audio, only the confirmed text, the raw transcription and the length.

## External dependencies

| Dependency | Why |
|---|---|
| .NET 10 SDK | Builds and runs the CLI. |
| Claude Code | Runs the agent and the evaluator subagent. |
| Git Bash (Windows) | Claude Code uses it for shell commands and heredocs. |
| Node.js 22 | Builds the web front end (only for the web app). |
| A Chromium browser (Chrome, Edge) | Needed only for voice answers (Web Speech API). Other browsers use typed answers. |
| PdfPig | The only runtime package of the Core and the CLI; extracts text from PDFs. |

## Assessment

Strengths: scores are reproducible and auditable, nothing depends on the model's arithmetic, the privacy boundary is simple, and the pieces are small and tested.

Known risks:

- Behavioral rules (never coach, record verbatim, obey exit codes) are enforced by prompts; the CLI guards limit the damage but cannot prevent every deviation.
- There is no lock between two Claude Code windows on one session. Atomic writes avoid corruption, but concurrent use is unsupported.
- An attempt can pass the 30-minute target because the minimum question count wins.
- No OCR, so scanned CVs must be re-exported.
- Web: every interview question is a round trip to `claude`, so there is a latency of seconds between answer and next question.
- Web: the stream-json flags of `claude -p` can change between Claude Code versions; the effective flags are in [web.md](web.md) and the process tests would fail first.
- Web: the Web Speech API is not standardized and exists only in Chrome and Edge; transcription quality on technical terms varies, and the user can edit the text before submitting.
- Web: there is no lock between the CLI and the web host on one session (the host serializes its own writes per session).
- The visual design gate (a local checker) is not part of CI.

## Roadmap

Done in 0.2: the web app with the voice pitch. Next candidates: voice answers in the interview, local speech-to-text instead of the browser's service, and an API adapter so the host can use a model provider other than Claude Code. The `--json` outputs and the versioned `me/` formats stay stable for all surfaces.
