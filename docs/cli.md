# CLI reference

`interviewer` is a deterministic command line tool. It never talks to a model and never makes a network request. The agent (Claude Code) calls it through the shell and reads stdout plus the exit code.

```text
dotnet interviewer <command> [args] [options]
```

Contributors can run it without installing, but slowly (MSBuild runs on every call): `dotnet run --project src/Interviewer.Cli -- <command> ...`.

## Global behavior

| Option | Meaning |
|---|---|
| `--home <dir>` | Workspace folder. Resolution order: `--home`, then the `INTERVIEWER_HOME` environment variable, then `./me`. |
| `--version` | Prints `interviewer <version>`. |
| `-h`, `--help` | Help for the tool or for one command (exit 0). |

- Options work in any position; `--opt value` and `--opt=value` are both accepted. A lone `-` is a positional argument (stdin) and `--` ends option parsing.
- Where a command takes `<file|->`, `-` reads stdin as UTF-8 and any other value is a path relative to the current directory. URLs are not supported.
- Errors go to stderr as `error: <message>` and the exit code says why.
- Color is used only when `NO_COLOR` is unset and stdout is not redirected.
- `--json` prints indented JSON with unescaped accents.

## Exit codes

| Code | Name | Meaning |
|---|---|---|
| 0 | Ok | Success. |
| 1 | Error | I/O problem, invalid config, corrupted or missing file, unknown session. |
| 2 | Usage | Bad argument or option, malformed session id, unsupported file format. |
| 3 | Review | Needs attention but not a failure: suspected prompt injection, short job description, interview budget exhausted (stop and go to feedback), nothing to resume, an unfinished session already exists. |
| 4 | Blocked | A guard refused the action: invalid evaluation, wrong phase, empty answer, CV with too little text. |
| 130 | Interrupted | Cancelled with Ctrl+C. |

A session id looks like `20261209-1430-acme` (`yyyyMMdd-HHmm` plus an optional slug) and is validated on every call.

## Workspace

### `init`

```text
interviewer init [--force] [--home <dir>]
```

Creates `me/` (config, README, `cv/`, `sessions/`, `tmp/`) from the embedded scaffold. `--force` overwrites an existing `config.json` and `README.md`.

Exit: 0 created; 1 the workspace already exists and `--force` was not given.

### `doctor`

```text
interviewer doctor [--json] [--home <dir>]
```

Prints one line per check, `ok  ` or `fix ` followed by a description and a hint: .NET runtime 10 or newer, workspace, `config.json` valid, CV imported (at least 200 characters), rubric valid (weights sum to 100), unfinished sessions (informational, never a failure).

Exit: 0 all checks ok; 1 at least one `fix`.

## CV

### `cv import`

```text
interviewer cv import <file> [--json] [--home <dir>]
```

Extracts text from `.pdf`, `.docx`, `.txt` or `.md` (case-insensitive) into `me/cv.txt`, keeps a copy in `me/cv/original.<ext>`, writes `me/cv.meta.json` and scans the text for prompt-injection patterns. Prints format, pages, characters, words and the path, plus every injection hit with a snippet. Files over 20 MB are refused. Scanned PDFs have no text layer, so nothing is imported (no OCR).

Exit: 0 imported; 3 imported, but injection patterns were found (the text is saved); 4 fewer than 200 non-blank characters or file too large (nothing overwritten); 2 unsupported extension such as `.doc` (save as PDF or DOCX); 1 corrupted, password-protected or missing file.

## Rubric and schemas

### `rubric show`

```text
interviewer rubric show [--phase <pitch|interview>] [--json] [--home <dir>]
```

Shows each criterion with id, name (in the config language), weight, description and the 0 / 5 / 10 anchors. `--json` prints the rubric, or only one phase with `--phase`.

Exit: 0.

### `schema`

```text
interviewer schema <name> [--home <dir>]
```

Prints an embedded JSON Schema. `<name>` is `evaluation`, `plan` or `config`.

Exit: 0; 2 unknown name.

## Sessions

An attempt is a session. Phases: `pitch`, `awaiting_jd`, `interview`, `done`, `abandoned`.

### `session new`

```text
interviewer session new [--label <text>] [--force] [--json] [--home <dir>]
```

Starts an attempt and snapshots the imported CV. The label becomes part of the id. If an unfinished session exists nothing is created, unless `--force` is given.

Exit: 0 created; 3 unfinished session exists; 4 no CV imported.

### `session list`

```text
interviewer session list [--json] [--home <dir>]
```

Lists sessions with phase, creation time and scores. Exit: 0.

### `session show`

```text
interviewer session show <id> [--json] [--home <dir>]
```

Prints the session state plus the computed budget (see `budget`). Exit: 0; 1 unknown session; 2 malformed id.

### `session current`

```text
interviewer session current [--json] [--home <dir>]
```

Prints the most recent unfinished session and its phase. Exit: 0; 3 none.

### `session pause`, `session resume`, `session abandon`

```text
interviewer session pause <id> [--home <dir>]
interviewer session resume <id> [--home <dir>]
interviewer session abandon <id> [--home <dir>]
```

`pause` stops the clock. `resume` ends the pause; if the session was not paused but was idle for 5 minutes or more, that gap is recorded as a pause. `abandon` ends an unfinished session without scores.

Exit: 0; 4 the action is not allowed in the current state (finished session, already paused).

### `session jd`

```text
interviewer session jd <id> <file|-> [--json] [--home <dir>]
```

Saves the job description (`me/sessions/<id>/jd.md`) and moves the session to the interview phase. Allowed in `awaiting_jd`, or in `interview` before the first question.

Exit: 0; 3 saved, but injection patterns were found or the text is under 300 characters (questions will be generic); 4 empty, over 100,000 characters, or wrong phase.

### `session extras`

```text
interviewer session extras <id> <file|-> [--json] [--home <dir>]
```

Saves optional extra study topics. Requires the job description and must happen before the first interview question. Exit codes are the same as `session jd`.

## Plan

### `plan set`

```text
interviewer plan set <id> <file|-> [--json] [--home <dir>]
```

Validates and saves the topic plan (`interviewer schema plan` prints the format): 3 to 15 topics, valid unique ids, at least one `jd` topic, at least one `extras` topic if extras exist, and a required-question total that fits the maximum. Prints the accepted topics and the minimum number of questions they require. Replacing the plan after the interview started is allowed only if every topic already used still exists.

Exit: 0; 4 validation issues (listed as `path: message`).

### `plan show`

```text
interviewer plan show <id> [--json] [--home <dir>]
```

Exit: 0; 1 there is no plan yet.

## Turns

### `turn ask`

```text
interviewer turn ask <id> <file|-> --phase <pitch|interview> [--kind <kind>] [--topic <topicId>]
                     [--difficulty <n>] [--follow-up-of <qid>] [--json] [--home <dir>]
```

Records a question before it is shown. The pitch question gets turn id `p1`; interview questions get `q1`, `q2`, and so on. For the interview, `--kind` (`concept`, `practical`, `trap`, `challenge`, `follow_up`), `--topic` (a plan topic id) and `--difficulty` (1-5) are required, and `--follow-up-of` is required exactly when the kind is `follow_up`. Questions are limited to 2,000 characters. Prints the turn id and "N of max".

Exit: 0; 4 a guard refused it (session paused, an open question must be answered first, wrong phase, no plan, unknown topic, or the interview is complete); 2 invalid option.

### `turn answer`

```text
interviewer turn answer <id> <turnId> [<file|->] [--skip] [--json] [--home <dir>]
```

Records the candidate's answer verbatim (line endings normalized, outer whitespace trimmed, limit 20,000 characters), or skips the question with `--skip` (score 0; the pitch cannot be skipped). Prints, for example, `Recorded q7 (62 words, 48s)`, followed by the budget block during the interview. The answer is always saved before the exit code is decided, and answers are accepted even after the time target.

Exit: pitch 0. Interview 0 (continue or wrap up) or 3 (stop: go to feedback). 4 empty answer, already answered, unknown turn, paused session; 2 answer text together with `--skip`, or neither.

### `transcript`

```text
interviewer transcript <id> [--phase <pitch|interview>] [--json] [--home <dir>]
```

Prints questions and answers as Markdown (or the turn array with `--json`). Only the candidate's answers (`A:`) are valid sources for evaluation quotes. Exit: 0.

### `budget`

```text
interviewer budget <id> [--json] [--home <dir>]
```

Prints the time and question budget:

```text
elapsed 12:30 / target 30:00 (3:00 reserved for feedback) · remaining 14:30 · over target 0:00
questions 14 asked (min 20, max 30) · avg 53s · fit 16 more → projected 30
verdict: continue · pace: ok
uncovered: kafka, k8s
kinds: concept 6, practical 4, trap 2, challenge 1, follow_up 1
```

`verdict` is `continue`, `wrap_up` or `stop`. `pace` is `ok`, `speed_up` or `over_time`. The time target is a guide: the CLI never stops the interview before `minQuestions`; it stops at `maxQuestions`, or when the target has passed and the minimum has been reached. `--json` prints the same data (`elapsedSeconds`, `remainingSeconds`, `overTargetSeconds`, `questionsThatFit`, `projectedTotal`, `uncoveredTopics`, `kindCounts`, and more).

Exit: 0 continue or wrap up; 3 stop.

## Evaluation and reports

### `eval submit`

```text
interviewer eval submit <id> <file|-> --phase <pitch|interview> [--dry-run] [--force] [--json] [--home <dir>]
```

Validates an evaluation draft against `interviewer schema evaluation` and the rubric, verifies every quote against the answers, CV, job description or extras, computes the total in code and, unless `--dry-run`, saves `evaluation.<phase>.json` and the scores (and the combined score when both phases are evaluated). Validation collects every issue instead of stopping at the first. `--force` replaces an existing evaluation and recalculates the scores.

Exit: 0 valid (prints the total and points per criterion, plus "dry run: nothing saved" if applicable); 4 issues or a guard (an interview turn is still open, wrong phase, already evaluated without `--force`).

### `report`

```text
interviewer report <id> [--print] [--home <dir>]
```

Writes `me/sessions/<id>/report.md` from the saved evaluations and prints its path, or the content with `--print`.

Exit: 0; 4 no evaluation saved yet.

### `history`

```text
interviewer history [--print] [--json] [--home <dir>]
```

Writes `me/HISTORY.md` with the scores of every attempt (abandoned ones excluded), their deltas, the weakest criterion and the trend. Prints the path, the content (`--print`) or the entries as JSON (`--json`).

Exit: 0.

## Typical loop

```text
session new -> turn ask / turn answer (repeat) -> eval submit -> report
```

See [ARCHITECTURE.md](ARCHITECTURE.md) for the full sequence and [HOW-TO-RUN.md](HOW-TO-RUN.md) for a walkthrough.
