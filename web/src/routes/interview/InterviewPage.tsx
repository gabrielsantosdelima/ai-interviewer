import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { AnswerResult, BudgetView, DocResult, DoctorItem, JobEvent, Turn } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { JudgmentUnavailable } from '../../components/JudgmentUnavailable';
import { Section } from '../../components/Section';
import pitch from '../pitch/Pitch.module.css';
import { DocNotes, ExtrasStep, JdStep } from './DocsStep';
import { PaceIndicator } from './PaceIndicator';
import { QuestionPanel } from './QuestionPanel';

type JobKind = 'plan' | 'next';

/** What the room shows, rebuilt from the Core's state only (phase, interview turns, the open one, the budget). */
type Stage =
  | { kind: 'loading' }
  | { kind: 'failed'; error: unknown }
  | { kind: 'not-ready'; phase: string }
  | { kind: 'jd' }
  | { kind: 'extras' }
  | { kind: 'working'; job: JobKind; steps: string[] }
  | { kind: 'job-failed'; job: JobKind; error: unknown }
  | { kind: 'unavailable'; job: JobKind; reason: string; fixes: DoctorItem[] }
  | { kind: 'question'; turn: Turn; number: number; focus: boolean }
  | { kind: 'between' }
  | { kind: 'ending'; error: unknown };

const workingText: Record<JobKind, string> = {
  plan: 'The interviewer is reading your CV and the job description.',
  next: 'The interviewer is choosing the next question.',
};

interface Loaded {
  label: string | null;
  budget: BudgetView | null;
  /** The stage to show, or where to go: the feedback (done), or end the interview first (the budget says stop). */
  next: Stage | 'feedback' | 'finish';
}

/** True for the Core's "the budget says stop" guard on the next question. */
function isOver(error: unknown): boolean {
  return error instanceof ApiError && error.status === 409 && /budget says stop|interview complete/i.test(error.detail);
}

export function InterviewPage() {
  const { id = '' } = useParams();
  const api = useApi();
  const navigate = useNavigate();
  const [stage, setStage] = useState<Stage>({ kind: 'loading' });
  const [label, setLabel] = useState<string | null>(null);
  const [budget, setBudget] = useState<BudgetView | null>(null);
  const [jd, setJd] = useState<DocResult | null>(null);
  const [extras, setExtras] = useState<DocResult | null>(null);
  const [opening, setOpening] = useState<number | null>(null);
  const unwatch = useRef<(() => void) | null>(null);
  // The plan job chains into the first next-question job; a ref breaks the self-reference of the callback.
  const runRef = useRef<(job: JobKind) => Promise<void>>(async () => {});
  const live = useRef(true);

  useEffect(() => {
    live.current = true;
    return () => {
      live.current = false;
      unwatch.current?.();
    };
  }, []);

  const safeSet = useCallback((next: Stage) => {
    if (live.current) setStage(next);
  }, []);

  // Ends the interview: the host skips the open question (if any), then the feedback screen starts the evaluation.
  const finish = useCallback(async () => {
    unwatch.current?.();
    safeSet({ kind: 'ending', error: null });
    try {
      await api.stopInterview(id);
      navigate(`/sessions/${encodeURIComponent(id)}/feedback`, { state: { evaluate: true } });
    } catch (error) {
      safeSet({ kind: 'ending', error });
    }
  }, [api, id, navigate, safeSet]);

  const refreshBudget = useCallback(async () => {
    try {
      const state = await api.getSession(id);
      if (live.current) setBudget(state.budget);
      return state.budget;
    } catch {
      return null;
    }
  }, [api, id]);

  // Rebuilds the room from the Core only: the session (and a resume), then the interview turns.
  const fetchRoom = useCallback(async (): Promise<Loaded> => {
    try {
      const state = await api.getSession(id);
      const phase = state.session.phase;
      if (phase === 'pitch' || phase === 'awaiting_jd' || phase === 'interview') {
        state.session = await api.resumeSession(id); // a gap of 5 minutes or more becomes a pause: the Core decides
      }
      const base = { label: state.session.label ?? id, budget: state.budget };
      if (phase === 'done') return { ...base, next: 'feedback' };
      if (phase === 'awaiting_jd') return { ...base, next: { kind: 'jd' } };
      if (phase !== 'interview') return { ...base, next: { kind: 'not-ready', phase } };
      const questions = await api.getTranscript(id, 'interview');
      const open = questions.findIndex((t) => !t.answeredAt);
      if (questions.length === 0) return { ...base, next: { kind: 'extras' } };
      if (open >= 0) return { ...base, next: { kind: 'question', turn: questions[open]!, number: open + 1, focus: false } };
      return { ...base, next: state.budget.verdict === 'stop' ? 'finish' : { kind: 'between' } };
    } catch (error) {
      return { label: null, budget: null, next: { kind: 'failed', error } };
    }
  }, [api, id]);

  const apply = useCallback(
    (loaded: Loaded) => {
      if (!live.current) return;
      if (loaded.label) setLabel(loaded.label);
      if (loaded.budget) setBudget(loaded.budget);
      if (loaded.next === 'feedback') navigate(`/sessions/${encodeURIComponent(id)}/feedback`, { replace: true });
      else if (loaded.next === 'finish') void finish();
      else setStage(loaded.next);
    },
    [id, navigate, finish],
  );

  useEffect(() => {
    void fetchRoom().then(apply);
  }, [fetchRoom, apply]);

  const load = useCallback(() => {
    unwatch.current?.();
    safeSet({ kind: 'loading' });
    void fetchRoom().then(apply);
  }, [fetchRoom, apply, safeSet]);

  const unavailable = useCallback(
    async (job: JobKind, reason: string) => {
      let fixes: DoctorItem[];
      try {
        fixes = (await api.doctor()).filter((item) => !item.ok);
      } catch {
        fixes = [];
      }
      safeSet({ kind: 'unavailable', job, reason, fixes });
    },
    [api, safeSet],
  );

  // Starts a plan or next-question job and follows it until its one terminal event.
  const run = useCallback(
    async (job: JobKind) => {
      unwatch.current?.();
      safeSet({ kind: 'working', job, steps: [] });
      let jobId: string;
      try {
        jobId = (await (job === 'plan' ? api.planInterview(id) : api.nextQuestion(id))).jobId;
      } catch (e) {
        if (isOver(e)) void finish();
        else if (e instanceof ApiError && e.code === 'judgment_unavailable') void unavailable(job, e.detail);
        else safeSet({ kind: 'job-failed', job, error: e });
        return;
      }
      const onEvent = (event: JobEvent) => {
        if (event.event === 'status') {
          if (live.current) {
            setStage((s) => (s.kind === 'working' ? { ...s, steps: [...s.steps, event.data.message] } : s));
          }
        } else if (event.event === 'plan') {
          void refreshBudget().then((b) => {
            if (b) setOpening(b.projectedTotal);
            void runRef.current('next');
          });
        } else if (event.event === 'question') {
          safeSet({ kind: 'question', turn: event.data.turn, number: event.data.number, focus: true });
          void refreshBudget();
        } else if (event.event === 'error') {
          if (event.data.code === 'judgment_unavailable') void unavailable(job, event.data.detail);
          else
            safeSet({
              kind: 'job-failed',
              job,
              error: new ApiError({ status: 0, code: event.data.code, detail: event.data.detail, issues: event.data.issues }),
            });
        }
      };
      unwatch.current = api.watchJob(jobId, { onEvent, onLost: load });
    },
    [api, id, finish, unavailable, refreshBudget, load, safeSet],
  );

  useEffect(() => {
    runRef.current = run;
  }, [run]);

  const closed = useCallback(
    (result: AnswerResult) => {
      setBudget(result.budget);
      if (result.budget.verdict === 'stop') void finish();
      else void run('next');
    },
    [finish, run],
  );

  const reload = load;

  const headAction: Partial<Record<typeof stage.kind, string>> = {
    jd: 'Go to the job description',
    extras: 'Go to the extras',
    question: 'Go to the question',
    between: 'Go to the next question',
  };

  return (
    <>
      <Section labelledBy="interview-h" head>
        <h1 id="interview-h">Technical interview</h1>
        <p className="lead">
          The second part of attempt <span className={pitch.attempt}>{label ?? id}</span>: questions from your CV and the job
          description, typed answers, about 30 minutes. Scores come only in the feedback.
        </p>
        {headAction[stage.kind] ? (
          <div className="btn-row">
            <a className="btn btn--secondary" href="#step-h">
              {headAction[stage.kind]}
            </a>
          </div>
        ) : null}
      </Section>

      <Section labelledBy="step-h">
        {stage.kind === 'loading' ? (
          <>
            <h2 id="step-h" className="visually-hidden">
              Interview state
            </h2>
            <p role="status">Loading the attempt…</p>
          </>
        ) : null}

        {stage.kind === 'failed' ? (
          <>
            <h2 id="step-h">Attempt not loaded</h2>
            <ErrorNotice error={stage.error} />
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={reload}>
                Try again
              </button>
            </div>
          </>
        ) : null}

        {stage.kind === 'not-ready' ? (
          <>
            <h2 id="step-h">Interview not open</h2>
            <p>
              {stage.phase === 'pitch'
                ? 'The interview opens once the pitch is answered and scored.'
                : 'This attempt was abandoned, so its interview cannot run.'}
            </p>
            <Link to={stage.phase === 'pitch' ? `/sessions/${encodeURIComponent(id)}/pitch` : '/'} className="link link--block">
              {stage.phase === 'pitch' ? 'Go to the pitch' : 'Go to the attempt'}
            </Link>
          </>
        ) : null}

        {stage.kind === 'jd' ? (
          <JdStep
            sessionId={id}
            onSaved={(result) => {
              setJd(result);
              safeSet({ kind: 'extras' });
            }}
          />
        ) : null}

        {stage.kind === 'extras' ? (
          <ExtrasStep
              sessionId={id}
              onDone={(result) => {
                setExtras(result);
                void run('plan');
              }}
              onStale={reload}
              notes={<DocNotes jd={jd} extras={null} />}
            />
        ) : null}

        {stage.kind === 'working' ? (
          <div className={pitch.panel}>
            <h2 id="step-h">{stage.job === 'plan' ? 'Interview preparation' : 'Next question'}</h2>
            {stage.job === 'plan' || budget === null || budget.questionsAsked === 0 ? <DocNotes jd={jd} extras={extras} /> : null}
            <div className={`card ${pitch.room}`} data-ui="room">
              {budget && stage.job === 'next' ? <PaceIndicator budget={budget} /> : null}
              <p className="status status--ok">{workingText[stage.job]}</p>
              {stage.steps.length > 0 ? (
                <ol className={pitch.steps} aria-live="polite" aria-label="Interviewer progress">
                  {stage.steps.map((step, i) => (
                    <li key={i}>{step}</li>
                  ))}
                </ol>
              ) : null}
            </div>
          </div>
        ) : null}

        {stage.kind === 'job-failed' ? (
          <div className={pitch.panel}>
            <h2 id="step-h">{stage.job === 'plan' ? 'Interview preparation' : 'Next question'}</h2>
            <div className={`card ${pitch.room}`} data-ui="room">
              <ErrorNotice
                error={stage.error}
                title={stage.job === 'plan' ? 'The interview plan was not created' : 'The next question was not created'}
              />
              <p>Nothing was recorded. A new try starts a fresh request to the interviewer.</p>
              <div className="btn-row">
                <button type="button" className="btn btn--primary" onClick={() => void run(stage.job)}>
                  Try again
                </button>
                <button type="button" className="btn btn--secondary" onClick={reload}>
                  Reload the attempt
                </button>
              </div>
            </div>
          </div>
        ) : null}

        {stage.kind === 'unavailable' ? (
          <div className={pitch.panel}>
            <h2 id="step-h">Interviewer status</h2>
            <div className={`card ${pitch.room}`} data-ui="room">
              <JudgmentUnavailable
                what={stage.job === 'plan' ? 'the interview cannot start yet' : 'the next question cannot be asked yet'}
                reason={stage.reason}
                fixes={stage.fixes}
              />
              <div className="btn-row">
                <button type="button" className="btn btn--primary" onClick={() => void run(stage.job)}>
                  Try again
                </button>
                <Link to="/setup" className="btn btn--secondary">
                  Open the setup checks
                </Link>
              </div>
            </div>
          </div>
        ) : null}

        {stage.kind === 'question' ? (
          <QuestionPanel
            key={stage.turn.id}
            sessionId={id}
            turn={stage.turn}
            number={stage.number}
            budget={budget}
            opening={opening}
            focus={stage.focus}
            notes={stage.number === 1 ? <DocNotes jd={jd} extras={extras} /> : null}
            onClosed={closed}
            onEnd={() => void finish()}
            onStale={reload}
          />
        ) : null}

        {stage.kind === 'between' ? (
          <div className={pitch.panel}>
            <h2 id="step-h">Next question</h2>
            <div className={`card ${pitch.room}`} data-ui="room">
              {budget ? <PaceIndicator budget={budget} /> : null}
              <p>Your answers so far are recorded. The interview continues with a new question.</p>
              <div className="btn-row">
                <button type="button" className="btn btn--primary" onClick={() => void run('next')}>
                  Ask the next question
                </button>
                <button
                  type="button"
                  className="btn btn--secondary"
                  onClick={() => {
                    if (window.confirm('End the interview now? The evaluation starts and the interview cannot be continued.')) {
                      void finish();
                    }
                  }}
                >
                  End interview
                </button>
              </div>
            </div>
          </div>
        ) : null}

        {stage.kind === 'ending' ? (
          <div className={pitch.panel}>
            <h2 id="step-h">Interview end</h2>
            <div className={`card ${pitch.room}`} data-ui="room">
              {stage.error ? (
                <>
                  <ErrorNotice error={stage.error} title="The interview did not end" />
                  <div className="btn-row">
                    <button type="button" className="btn btn--primary" onClick={() => void finish()}>
                      Try again
                    </button>
                  </div>
                </>
              ) : (
                <p role="status">Ending the interview and opening the feedback…</p>
              )}
            </div>
          </div>
        ) : null}
        <div className="btn-row">
          <Link to="/" className="btn btn--secondary">
            Back to the start
          </Link>
        </div>
      </Section>
    </>
  );
}
