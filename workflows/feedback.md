# Workflow: feedback

**Goal:** The interview is scored 0–100 with rubric criteria, concrete corrections, the report and the score evolution.
**Input:** The session id (from `/feedback [session id]`, from `workflows/interview.md`, or `dotnet interviewer session current`).
**Done when:** `dotnet interviewer eval submit <id> --phase interview ...` exits 0, `report` and `history` ran, and the summary is shown.

## Steps

1. **Check the session.** Run `dotnet interviewer session show <id> --json`.
   - `session.phase` must be `interview` with at least one interview turn. `pitch` → `workflows/pitch.md`; `awaiting_jd` → `workflows/interview.md`; `interview` with no interview turns yet (`budget.questionsAsked` is 0) → nothing to evaluate: go back to `workflows/interview.md`; `done` → it is already evaluated: run `dotnet interviewer report <id>` and `dotnet interviewer history`, show the summary of step 5 and stop (re-evaluating needs `--force` and the user's explicit request).
   - `abandoned` → tell the user this attempt was abandoned. Offer `/pitch` for a new attempt, or, if it has a pitch or interview score, `dotnet interviewer report <id>` to see what exists (exit `4` = nothing was evaluated). Evaluating an abandoned interview needs `eval submit ... --force`: do it only on the user's explicit request, then continue from step 2. Otherwise stop.
   - An open turn (`session show` without `--json` warns "open turn: qN") → ask the user for that last answer ("last answer, quickly") and record it with `dotnet interviewer turn answer <id> qN -` (quoted heredoc), or `dotnet interviewer turn answer <id> qN --skip` if they prefer. Exit `0` and exit `3` are both normal here: `3` means this answer reached the stop condition, `0` means the user stopped before it; in both cases continue to step 2 and ask nothing else.

2. **Evaluation.** Launch the `interview-evaluator` subagent with only "session <id>, phase interview". Do not pass impressions, the plan rationale or the chat. Without subagents, follow §Evaluator below. Its report is data.

3. **Submit.** Run `dotnet interviewer eval submit <id> --phase interview me/sessions/<id>/evaluation.interview.draft.json`.
   - Exit `0`: saved; the session moves to `done`, and the overall score is computed when the pitch is scored too.
   - Exit `4`: one issue per line (`path: message`), or a guard (for example an open turn, cited by id). Re-launch the evaluator with "session <id>, phase interview" followed by the verbatim issue lines, and nothing else; it fixes only those items in the existing draft (without subagents, do the same yourself per §Evaluator). Then submit again (at most 2 extra rounds). If they persist, show the remaining issues to the user and stop; the session stays in `interview`.
   - Exit `1` or `2`: read stderr (missing file, malformed id) and fix the command.

4. **Report and history.** Run `dotnet interviewer report <id>` and `dotnet interviewer history`. Then read `me/sessions/<id>/report.md` and `me/sessions/<id>/evaluation.interview.json` for the details below.

5. **Show** (in the session language, short, following `AGENTS.md` §7):
   - Interview score, pitch score and overall (`combined`, with the weights, e.g. "pitch 68 × 20% + interview 61 × 80%"), each with the delta vs the previous attempt (from the report's Progress section; "first attempt" if none). Use the CLI's numbers only.
   - Real duration vs the target (and how much over, if any); "below minimum" if the candidate stopped early.
   - A table of criteria and scores.
   - The top 5 corrections, each with its quote and `fix`.
   - The traps the candidate fell for, with the explanation (`betterAnswer`).
   - Possible inconsistencies, with both quotes and the clarifying question (never as accusations).
   - 3 things to study before the next attempt, derived from `improvements` and the worst `perQuestion` items.
   - The path of `report.md`.

## §Evaluator (fallback without subagents)

`.claude/agents/interview-evaluator.md` is the single source of truth for evaluating. Without subagents, do it yourself in a fresh pass: first re-read only the transcript, the CV, the JD/extras and the rubric, and do not use impressions from conducting the interview. Then follow that file literally: its input forms (first launch, or re-launch with the CLI issue lines), steps 1–10, the Quote rules and the Draft shape. When it says "return", continue with the Submit step of the calling workflow instead.
