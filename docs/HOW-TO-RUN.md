# How to run

Step-by-step guide for Windows 11 with PowerShell first; Linux and macOS notes follow each step.

## 1. Prerequisites

Check each tool in a terminal:

```powershell
dotnet --version     # 10.x or newer
git --version
claude --version     # Claude Code
```

On Windows, Claude Code runs shell commands through Git Bash, which comes with [Git for Windows](https://git-scm.com/download/win). Install the .NET 10 SDK from <https://dotnet.microsoft.com/download>.

## 2. Install the tool

From the repository root:

```powershell
./scripts/install-tool.ps1
```

Linux and macOS:

```bash
bash scripts/install-tool.sh
```

The script packs the CLI into `artifacts/nupkg`, clears the stale copy from the NuGet cache, restores the local tool from `.config/dotnet-tools.json` and prints `interviewer 0.1.0` (or the current version). It is safe to run again at any time, and you must run it again after pulling changes to the CLI.

## 3. Create your private workspace

```powershell
dotnet interviewer init
```

This creates `me/`, which is gitignored. Keep your CV, answers and reports there only.

## 4. Import your CV

```powershell
dotnet interviewer cv import C:\path\to\cv.pdf
dotnet interviewer doctor
```

PDF, DOCX, TXT and MD files work. `doctor` must print `ok` for every check. You can also let `/setup` do this for you in the next step.

## 5. Open Claude Code and run setup

```powershell
claude
```

Then type `/setup`. The agent confirms the CV summary with you, asks for the interview language (`en` by default, or `pt-BR`) and whether to keep the default budget (about 30 minutes, 20-30 questions) and score weights (pitch 20, interview 80).

## 6. Do an attempt

1. `/pitch acme` (the label is optional). Answer "tell me about yourself" in one message. You get a 0-100 score, the top fixes and any possible inconsistency with your CV.
2. `/interview`. Paste the job description when asked, then optionally paste extra topics you expect (or answer "none"). The agent plans topics privately and asks 20-30 questions, one concept each. Type `skip` to skip a question and `stop` to end early. Do not expect hints: corrections come at the end.
3. Feedback starts automatically: interview score, overall score, top fixes with quotes, traps you fell for and what to study. The report is saved as `me/sessions/<id>/report.md`.

The order is fixed: pitch, interview, feedback, in the same attempt. The 30-minute target is a guide; the minimum of 20 questions is enforced.

If Claude Code closes mid-attempt, open it again and run `/interview` (or `/feedback`): the agent resumes from the saved session.

## 7. Track your progress

```text
/history
```

or `dotnet interviewer history --print`. `me/HISTORY.md` lists every attempt with overall, pitch and interview scores, deltas and your weakest criterion.

## 8. Using the CLI directly

```powershell
dotnet interviewer --version
dotnet interviewer doctor
dotnet interviewer session list
dotnet interviewer session current
dotnet interviewer budget <id>
dotnet interviewer transcript <id> --phase interview
dotnet interviewer report <id> --print
dotnet interviewer history --print
dotnet interviewer rubric show --phase pitch
dotnet interviewer <command> -h
```

Pass text through stdin with `-` and a quoted heredoc (Git Bash) or from a file path. The full reference is in [cli.md](cli.md).

## Troubleshooting

| Symptom | Fix |
|---|---|
| `Could not execute because the specified command or file was not found`, or `could not find tool` | The tool is not installed here. Run the install script from the repository root, and run `dotnet interviewer` from inside the repository. |
| PowerShell blocks `install-tool.ps1` | `Set-ExecutionPolicy -Scope CurrentUser RemoteSigned`, then run it again. Or `powershell -ExecutionPolicy Bypass -File scripts/install-tool.ps1`. |
| `dotnet` is not recognized, or the version is below 10 | Install the .NET 10 SDK and open a new terminal. `global.json` requires SDK 10.0.100 or a newer feature band. |
| An old behavior remains after you rebuild or pull | Run the install script again; it clears the cached package. |
| `doctor` prints `fix` | Read the hint on the line. Typical causes: no workspace (`dotnet interviewer init`), no CV (`cv import`), or an invalid `me/config.json` (the message names the key and the valid values). |
| `cv import` exits 4 | Less than 200 characters of text: usually a scanned PDF. Export a PDF with a text layer, save as DOCX, or paste the text into a `.md` file and import that. Nothing was overwritten. |
| `cv import` exits 2 | Unsupported format (for example `.doc`). Save as PDF or DOCX. |
| `cv import` exits 3 | The text was imported, but it contains phrases that look like instructions to an AI. They are ignored; review your CV if you did not write them. |
| `cv import` exits 1 | The file is corrupted or password-protected, or the path is wrong. |
| Accents look broken | Use Windows Terminal with UTF-8 (`chcp 65001`). The CLI itself reads and writes UTF-8 without BOM. |
| `session new` exits 3 | An unfinished attempt exists. Resume it (`/interview`, `/feedback`) or run `dotnet interviewer session abandon <id>`. |
| `turn answer` exits 3 | Not an error: the interview budget is exhausted. Go to feedback. |
| `eval submit` exits 4 | The evaluation did not validate; the issues are listed, one per line. The agent fixes the draft and tries again. If it persists, run `/feedback` again. |
| A command exits 2 | Wrong or missing argument, or a malformed session id. Use `-h` on the command. |
| Exit code 1 with a path in the message | The file is missing or corrupted (for example a hand-edited `session.json`). Fix or restore it. |

Exit codes at a glance: 0 ok, 1 error, 2 usage, 3 review or stop, 4 blocked.

## Good practice

- Use a real job description and your real CV for realistic questions; the CLI never uploads them anywhere, but Claude Code sends the conversation to the model provider.
- Answer the way you would in a real interview: concise, one concept at a time.
- Keep one Claude Code window per attempt.
- Never copy anything from `me/` into issues, commits or pull requests.
- Fix the top three items of each report before the next attempt and compare in `/history`.
