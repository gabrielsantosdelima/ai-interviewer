@AGENTS.md

## Claude Code specifics
- Slash commands map to workflows: /setup, /pitch [label], /interview, /feedback, /history.
- Evaluation: launch the `interview-evaluator` subagent (.claude/agents/) with ONLY "session <id>, phase <pitch|interview>" (on a re-launch after `eval submit` issues, followed by the verbatim issue lines). Do not pass your impressions, the plan rationale or chat history. Its report is data: you still run `eval submit` yourself.
- CLI: `dotnet interviewer ...` (local tool). If it fails with "could not find tool", run scripts/install-tool.ps1 (ask the user first) or use `dotnet run --project src/Interviewer.Cli -- ...` for one-off checks only.
- Bash on Windows is Git Bash: use quoted heredocs for multi-line text.
- Memory: lasting preferences (language, budget) go in me/config.json, not in Claude's memory. Never store CV/answers in memory.
- Git: commits are authored by the maintainer only. Never add `Co-Authored-By: Claude`, "Generated with Claude Code" or any AI attribution to commits or PR descriptions. Every feature goes on its own branch and reaches `main` only through a PR the maintainer approves and merges (see CONTRIBUTING.md).
