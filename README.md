# ai-interviewer

Turn Claude Code into a demanding, honest technical interviewer that scores you 0–100 with quoted evidence.

[![CI](https://github.com/gabrielsantosdelima/ai-interviewer/actions/workflows/ci.yml/badge.svg)](https://github.com/gabrielsantosdelima/ai-interviewer/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)
[![.NET 10](https://img.shields.io/badge/.NET-10-512bd4.svg)](https://dotnet.microsoft.com/)
[![Node 22](https://img.shields.io/badge/Node-22-339933.svg)](https://nodejs.org/)
[![AGENTS.md](https://img.shields.io/badge/AGENTS.md-supported-green.svg)](AGENTS.md)

## Why

Mock interviews with a friend are rare, and a plain chatbot tends to flatter you or invent feedback. This project is a personal technical-interview trainer that uses Claude Code as the engine and splits the work in two:

- **The agent judges.** It plays a tech lead, writes every question from your own CV and the job description, and never coaches during the interview.
- **Code checks.** A small .NET CLI keeps the clock, enforces the question budget, validates every evaluation and computes the score. Every score and every "possible inconsistency" must quote your answers, your CV or the job description literally, and the CLI rejects quotes it cannot find.

What you get:

- A **pitch** ("tell me about yourself") scored 0–100 against explicit criteria, with inconsistency detection against your CV.
- A **job-description-driven technical interview** of 20–30 questions generated from your context (CV, JD, extra topics). There is no fixed question bank.
- A **final feedback** scored 0–100, with the top fixes, the traps you fell for and what to study next.
- Pitch and interview scored separately, plus a **combined score** (default weights 20 / 80, configurable).
- A history that shows your progress across attempts.

## What a session looks like

```text
> /pitch acme
Tell me about yourself, your experience and the projects you have worked on, briefly.
> (you answer in one message)
Pitch: 68/100 (+7 vs last)
Fix first: (1) quantify impact ... (2) name your role in the migration ... (3) cut the intro
Possible inconsistency: "I led the migration" vs CV "Took part in the migration"
> /interview      (you paste the job description; the agent plans topics privately)
Question 1: ...   (20-30 questions, ~1 minute each; "skip" and "stop" are always available)
> /feedback       (runs automatically at the end)
Interview: 61/100 · Overall: 62/100 · Report: me/sessions/<id>/report.md
```

## Requirements

- [.NET 10 SDK](https://dotnet.microsoft.com/download) (`dotnet --version` prints 10.x)
- [Claude Code](https://docs.claude.com/en/docs/claude-code) (`claude --version`)
- Git (on Windows, Git for Windows provides the Git Bash that Claude Code uses for shell commands)
- [Node.js 22](https://nodejs.org/) or newer, only for the web app

## Quickstart

PowerShell (Windows):

```powershell
git clone https://github.com/gabrielsantosdelima/ai-interviewer.git
cd ai-interviewer
./scripts/install-tool.ps1
dotnet interviewer init
claude
# then, inside Claude Code: /setup
```

Linux and macOS:

```bash
git clone https://github.com/gabrielsantosdelima/ai-interviewer.git
cd ai-interviewer
bash scripts/install-tool.sh
dotnet interviewer init
claude
# then, inside Claude Code: /setup
```

Inside Claude Code:

| Command | What it does |
|---|---|
| `/setup` | Imports your CV (PDF or DOCX), checks the workspace, sets language and budget. |
| `/pitch [label]` | Starts an attempt: the pitch question, scored 0–100. |
| `/interview` | Asks for the job description (and optional extra topics), then runs the timed interview. |
| `/feedback` | Final 0–100 evaluation and the report (runs automatically after the interview). |
| `/history` | Score evolution across attempts. |

The order within an attempt is fixed: pitch, then interview, then feedback. See [docs/HOW-TO-RUN.md](docs/HOW-TO-RUN.md) for a step-by-step guide and troubleshooting.

## Web app

The same attempt (pitch, interview, feedback, history) in your browser, with the pitch answerable by voice. It runs on your machine only (`127.0.0.1`) over the same workspace as the CLI, and uses your Claude Code login for the interviewer and the evaluator.

```powershell
./scripts/start-web.ps1        # Linux and macOS: bash scripts/start-web.sh
```

Then open <http://127.0.0.1:5080>. The script checks Node and .NET, installs the front-end packages on the first run, builds the app and starts the host (`--port` / `-Port` changes the port). Voice answers need Chrome or Edge; other browsers use typed answers. Details and troubleshooting: [docs/HOW-TO-RUN.md](docs/HOW-TO-RUN.md#web-app) and [docs/web.md](docs/web.md).

## What's inside

```text
AGENTS.md, CLAUDE.md     instructions for the agent (judgment layer)
workflows/               step-by-step workflows: setup, pitch, interview, feedback
.claude/                 slash commands and the interview-evaluator subagent
rubric/, schemas/        scoring rubric and JSON Schemas (embedded in the CLI)
src/Interviewer.Core     deterministic logic, no console I/O
src/Interviewer.Cli      the `interviewer` command
src/Interviewer.Web      the local web host (loopback only, same Core)
web/                     the React front end and its browser tests (Playwright)
tests/                   xUnit tests and the host used by the browser tests
me/                      your private workspace (gitignored, created by `init`)
```

The CLI, in short (full reference: [docs/cli.md](docs/cli.md)):

| Command | What it guarantees |
|---|---|
| `init`, `doctor` | A valid private workspace; every check prints `ok` or `fix` with a hint. |
| `cv import` | Faithful text extraction; scanned or empty CVs are refused instead of silently accepted; prompt-injection patterns are flagged. |
| `session ...`, `plan ...` | Phase guards, atomic writes, validated ids and topic plan. |
| `turn ask`, `turn answer` | Questions are recorded before they are shown; answers are stored verbatim. |
| `budget` | Pace and verdict from the real clock; the minimum question count is never skipped. |
| `eval submit` | Every quote is verified, every issue is listed, and the score is computed by code. |
| `report`, `history` | Markdown report and history with deltas and the weakest criterion. |

How the pieces fit together: [docs/ARCHITECTURE.md](docs/ARCHITECTURE.md).

## Privacy

Everything about you lives in `me/`, which is gitignored and never committed: your CV, the job descriptions, your answers, evaluations and reports. The CLI never makes a network request and never writes outside the workspace. The text you type goes to your Claude Code model provider like any other Claude Code conversation, so follow your own rules about what you paste.

The web app listens on the loopback address only, so nothing else on your network can reach it. Answering the pitch by voice is optional: with your consent (asked before the first recording), your browser sends the audio to its own speech service to be transcribed (Google in Chrome, Microsoft in Edge). ai-interviewer never receives or stores the audio; it keeps only the text you confirm and the browser's raw transcription. "Type instead" is always available, and nothing is sent to a speech service without your consent. See [SECURITY.md](SECURITY.md).

## Responsible use

This is a practice tool. The score is a calibrated opinion based on what you typed, not a hiring verdict, and it does not predict how a real interviewer will rate you.

## Limitations

- Only Claude Code is supported and tested. `AGENTS.md` follows the open convention, but other agents are out of scope for v1.
- Voice answers exist only for the pitch, in the web app, in Chrome or Edge. The interview is typed.
- No OCR: a scanned PDF is refused; export a PDF with a text layer, a DOCX, or paste the text.
- Behavior rules in the workflows are enforced by prompts plus the CLI guards. A model can still misbehave, which is why scoring is checked by code.
- No lock between two Claude Code windows on the same session: use one at a time.
- The 30-minute target is a pace guide. The 20-question minimum wins, so an attempt can run past it (the report shows by how much).

## Roadmap

Version 0.2 added the web app and the voice pitch. Next candidates: voice answers in the interview, local speech-to-text instead of the browser's service, and an API adapter for other model providers.

## Contributing

Contributions are welcome; read [CONTRIBUTING.md](CONTRIBUTING.md) first. Changes are listed in [CHANGELOG.md](CHANGELOG.md).

## License

[MIT](LICENSE)
