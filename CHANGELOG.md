# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## Unreleased

### Added

- Dark mode in the web app: follows the system preference, or the choice made with the header button.
- "Check again" on the Setup checks.

### Changed

- Web app redesign: the interviewer's side and the candidate's side share the screen, with a new palette, typography and motion (reduced motion is respected). Literal quotes used as evidence are highlighted.
- The web app opens on Setup while a check is failing and no attempt is unfinished; Attempt is the first screen once everything is ready.
- README rewritten: what the project does, how to run it, screenshots.

## [0.2.0]

### Added

- Web app: `src/Interviewer.Web` (a loopback-only host over the same Core, with an HTTP/SSE API documented in `docs/web-api.md`) and `web/` (React front end with Setup, Attempt, pitch room, interview room, feedback report and History). Start it with `scripts/start-web.ps1` or `scripts/start-web.sh`.
- Voice pitch: answer the pitch by voice with the browser's speech recognition (Chrome and Edge), after an explicit consent; review and edit the transcription before submitting; "Type instead" always works.
- The interviewer and the evaluator run through headless Claude Code in the web host; the Core still validates and records everything.
- `voice` section in `config.json` and an optional `voice` block on the pitch turn of `transcript.json` (additive: sessions and transcripts without voice are unchanged, and the CLI behaves as before).
- Browser tests (Playwright) over a host with a scripted interviewer, and the `web` and `e2e` jobs in CI.

### Changed

- Version 0.2.0.

## [0.1.0]

### Added

- Initial release: pitch, technical interview, feedback, CLI `interviewer`.
- Pitch scored 0-100 against a published rubric, with quote-verified evidence and possible-inconsistency detection against the CV.
- Technical interview of 20-30 questions generated from the CV, the job description and optional extra topics; time target as a pace guide, minimum question count enforced by the CLI.
- Final 0-100 interview score, combined score (default weights pitch 20 / interview 80), Markdown report and attempt history.
- Judgment layer for Claude Code: `AGENTS.md`, `CLAUDE.md`, workflows, slash commands and the `interview-evaluator` subagent.
- Deterministic CLI distributed as a dotnet local tool, with install scripts for PowerShell and bash and a CI smoke test on Linux and Windows.
