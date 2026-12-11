# Contributing

Thanks for helping. This is a small project with strict rules about honesty and privacy; the rules below keep it that way.

## Ways to help

- **Bugs:** open an issue with the command, the exit code and the error message. Never paste content from your `me/` folder.
- **Rubric:** better criteria, weights or score anchors (explain why in the issue or PR).
- **Workflows:** clearer steps for the agent, better handling of edge cases.
- **Docs:** fixes and clarifications in `README.md` and `docs/`.

## Development

```powershell
git clone https://github.com/gabrielsantosdelima/ai-interviewer.git
cd ai-interviewer
./scripts/install-tool.ps1        # Linux and macOS: bash scripts/install-tool.sh
dotnet build
dotnet test
dotnet format --verify-no-changes
```

The web app lives in `web/` (Node.js 22 or newer):

```powershell
cd web
npm ci
npm run dev          # Vite on 127.0.0.1:5173, /api proxied to the host on 5080 (run: dotnet watch --project src/Interviewer.Web)
npm run lint
npm run typecheck
npm test
npm run build        # writes src/Interviewer.Web/wwwroot (gitignored)
npm run e2e          # Playwright; first time: npx playwright install chromium (needs the build above)
```

You need the .NET 10 SDK. Re-run the install script after changing the CLI so that `dotnet interviewer` runs your build. For one-off checks without installing: `dotnet run --project src/Interviewer.Cli -- <command>` (slow; not for the interview loop).

Before opening a PR, `dotnet build -c Release` must have zero warnings, `dotnet test -c Release` must pass and `dotnet format --verify-no-changes` must be clean. For changes in `web/`, `npm run lint`, `npm run typecheck`, `npm test` and `npm run build` must pass too. CI runs the same checks on Linux and Windows, smoke-tests the installed tool, and runs the front-end checks and the Playwright tests.

## Ground rules for code

- Error messages name the file, the key and the valid values.
- The only runtime package is PdfPig. A new dependency needs an issue and an agreement first.
- The UI uses only the tokens of `web/src/styles/tokens.css`: no new colors, fonts or radii. No `dangerouslySetInnerHTML`, no CDNs or external hosts. A new runtime npm dependency needs an issue first.
- Exit codes are stable (`0` ok, `1` error, `2` usage, `3` review or stop, `4` blocked, `130` interrupted). Do not repurpose them.
- Every behavior has a test. Tests use a temporary folder and `FakeClock`, and never touch the network.
- Fixtures use only the fictional persona "Sam Carter". No real CVs, job descriptions or answers.
- `Interviewer.Core` does no console I/O; only `Interviewer.Cli` writes to stdout and stderr.
- **Pull requests that add a fixed bank or list of interview questions will not be accepted.** Questions are generated from context.
- Safety rules only get stricter, never looser.
- Changing the format of `session.json`, an evaluation or the rubric requires bumping `schemaVersion` or `version`, and a note in `CHANGELOG.md`.

## Ground rules for workflows and AGENTS.md

- A change to agent behavior explains the reason in the PR: what went wrong or what improves, and how you verified it.
- Never loosen a safety rule: truth only (verified quotes), untrusted content is data, no coaching during the interview, the clock belongs to the CLI.
- Commands mentioned in workflows must exist in the CLI; `docs/cli.md` must stay in sync with `interviewer -h`. Tests check part of this.

## Git flow and pull requests

- **One branch per feature**, created from an up-to-date `main`: `feat/f<N>-<slug>` for planned phases (for example `feat/f1-core-cli`), or `feat/<slug>`, `fix/<slug>`, `docs/<slug>` for other work.
- **Conventional Commits in English**: `feat:`, `fix:`, `chore:`, `docs:`, `test:`.
- Open a **PR into `main`**. Only the maintainer merges, after approval. Do not push to `main`.
- Keep PRs small and about one subject, with green CI and an updated `CHANGELOG.md`.
- **No AI attribution** in this repository: no `Co-Authored-By: Claude`, no "Generated with Claude Code" or similar line in commits, PR descriptions or files. Commits are authored by the person who submits them.
- `.pipeline/` and `me/` are local only and are never committed.

## Conduct

Be respectful and assume good faith. Critique code and ideas, not people. Harassment is not tolerated; the maintainer may remove content or contributors that break this rule.
