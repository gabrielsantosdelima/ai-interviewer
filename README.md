# ai-interviewer

A mock technical interview platform that runs on your computer. It interviews you from your own CV and a real job description, then scores you 0–100 with your own words as evidence.

[![CI](https://github.com/gabrielsantosdelima/ai-interviewer/actions/workflows/ci.yml/badge.svg)](https://github.com/gabrielsantosdelima/ai-interviewer/actions/workflows/ci.yml)
[![License: MIT](https://img.shields.io/badge/license-MIT-blue.svg)](LICENSE)

![The interview room: the question on the left, the typed answer on the right](docs/images/interview.png)

## What it does

An attempt has three steps, always in this order:

1. **Pitch.** You answer "tell me about yourself", by voice or typed, and get a score.
2. **Interview.** You paste a job description and answer 20–30 questions, with a 30-minute target. The questions come from your CV and that job description, not from a question bank, and some contain a false premise on purpose. There are no hints and no scores until the end.
3. **Feedback.** You get an interview score, an overall score (pitch 20%, interview 80% by default), what to fix first, possible inconsistencies with your CV and a better answer for each question. The history compares your attempts.

AI and code have separate jobs:

| Who | Does what |
|---|---|
| Interviewer agent (Claude Code) | Plans the topics, asks the questions and follows up on your answers. |
| Evaluator agent (Claude Code, separate context) | Rates each criterion of a fixed [rubric](rubric/rubric.v1.json) and quotes the evidence. |
| .NET code | Keeps the clock and the question count, rejects any quote it cannot find in the source text, and computes the scores. |

## How to run

You need:

- [.NET 10 SDK](https://dotnet.microsoft.com/download)
- [Node.js 22](https://nodejs.org/) or newer
- [Claude Code](https://docs.claude.com/en/docs/claude-code), installed and logged in
- Git (on Windows, Git for Windows)
- Chrome or Edge, only to answer the pitch by voice

**Windows (PowerShell)**

```powershell
git clone https://github.com/gabrielsantosdelima/ai-interviewer.git
cd ai-interviewer
./scripts/install-tool.ps1
./scripts/start-web.ps1
```

**Linux and macOS**

```bash
git clone https://github.com/gabrielsantosdelima/ai-interviewer.git
cd ai-interviewer
bash scripts/install-tool.sh
bash scripts/start-web.sh
```

Open <http://127.0.0.1:5080>. The first time, the app opens on **Setup**: create the workspace, import your CV (PDF, DOCX, TXT or MD) and wait until every check is ready. Then go to **Attempt** and start.

To use another port, add `-Port 5090` (PowerShell) or `--port 5090` (bash). Ctrl+C stops the app.

**In the terminal instead.** The same attempt runs inside Claude Code, without Node.js. After `install-tool`, run `dotnet interviewer init` and `claude`, then type `/setup`, `/pitch`, `/interview` and, at any time, `/history`. The feedback starts when the interview ends.

Something failed? See the [step-by-step guide and troubleshooting](docs/HOW-TO-RUN.md).

## Screenshots

The candidate, the job and the scores below are fictional sample data.

**Setup:** workspace checks, CV and interview settings.

![Setup screen with every workspace check ready](docs/images/setup.png)

**Pitch:** answer by voice or typed; you can edit the transcription before submitting.

![Pitch screen with the question and the recording controls](docs/images/pitch.png)

**Feedback, scores:** overall, interview and pitch, compared with the last attempt.

![Feedback screen with the three scores](docs/images/feedback-scores.png)

**Feedback, fixes:** each fix shows the quote it is based on.

![Feedback screen with the fixes and the highlighted quotes](docs/images/feedback-fixes.png)

**History:** the overall score of every attempt.

![History screen with the score chart](docs/images/history.png)

**Dark mode:** follows the system, or use the button in the header.

![The interview room in dark mode](docs/images/interview-dark.png)

## Privacy and limits

- Your CV, answers and reports are stored in `me/`, which is gitignored. The app listens on `127.0.0.1` only.
- What the agents read (CV, job description, answers) goes to the model provider of your Claude Code login.
- Voice is optional and asks for consent first: the browser sends the audio to its own speech service (Google in Chrome, Microsoft in Edge). The app never receives the audio. Details in [SECURITY.md](SECURITY.md).
- Voice works only for the pitch. A scanned PDF without a text layer is refused.
- The score is a practice opinion, not a hiring verdict.

## Documentation

- [How to run](docs/HOW-TO-RUN.md): step by step, both flows, troubleshooting
- [Architecture](docs/ARCHITECTURE.md): how the agents and the code fit together
- [Web app](docs/web.md) and [HTTP API](docs/web-api.md)
- [CLI reference](docs/cli.md)
- [Contributing](CONTRIBUTING.md) and [changelog](CHANGELOG.md)

## License

[MIT](LICENSE)
