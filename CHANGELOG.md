# Changelog

All notable changes to this project are documented here. The format follows
[Keep a Changelog](https://keepachangelog.com/en/1.1.0/) and the project uses
[Semantic Versioning](https://semver.org/).

## Unreleased

## [0.1.0]

### Added

- Initial release: pitch, technical interview, feedback, CLI `interviewer`.
- Pitch scored 0-100 against a published rubric, with quote-verified evidence and possible-inconsistency detection against the CV.
- Technical interview of 20-30 questions generated from the CV, the job description and optional extra topics; time target as a pace guide, minimum question count enforced by the CLI.
- Final 0-100 interview score, combined score (default weights pitch 20 / interview 80), Markdown report and attempt history.
- Judgment layer for Claude Code: `AGENTS.md`, `CLAUDE.md`, workflows, slash commands and the `interview-evaluator` subagent.
- Deterministic CLI distributed as a dotnet local tool, with install scripts for PowerShell and bash and a CI smoke test on Linux and Windows.
