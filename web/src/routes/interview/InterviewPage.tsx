import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { AnswerResult, BudgetView, DocResult, DoctorItem, JobEvent, Turn } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { JudgmentUnavailable } from '../../components/JudgmentUnavailable';
import { RoomHead, Table } from '../../components/Table';
import { TakingNotes } from '../../components/Voice';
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

  const head = <RoomHead id="interview-h" title="Technical interview" attempt={label ?? id} />;
  const pace = budget && budget.questionsAsked > 0 ? <PaceIndicator budget={budget} /> : null;
  const said = (title: string, more?: ReactNode) => (
    <>
      {head}
      <h2>{title}</h2>
      {more}
    </>
  );

  switch (stage.kind) {
    case 'loading':
      return (
        <Table turn="theirs" theirs={head}>
          <p role="status">Loading the attempt…</p>
        </Table>
      );

    case 'failed':
      return (
        <Table turn="yours" theirs={said('Attempt not loaded')}>
          <ErrorNotice error={stage.error} />
          <div className="btn-row">
            <button type="button" className="btn btn--primary" onClick={load}>
              Try again
            </button>
          </div>
        </Table>
      );

    case 'not-ready':
      return (
        <Table turn="yours" theirs={said('Interview not open')}>
          <p>
            {stage.phase === 'pitch'
              ? 'The interview opens once the pitch is answered and scored.'
              : 'This attempt was abandoned, so its interview cannot run.'}
          </p>
          <Link to={stage.phase === 'pitch' ? `/sessions/${encodeURIComponent(id)}/pitch` : '/'} className="link link--block">
            {stage.phase === 'pitch' ? 'Go to the pitch' : 'Go to the attempt'}
          </Link>
        </Table>
      );

    case 'jd':
      return (
        <JdStep
          head={head}
          sessionId={id}
          onSaved={(result) => {
            setJd(result);
            safeSet({ kind: 'extras' });
          }}
        />
      );

    case 'extras':
      return (
        <ExtrasStep
          head={head}
          sessionId={id}
          onDone={(result) => {
            setExtras(result);
            void run('plan');
          }}
          onStale={load}
          notes={<DocNotes jd={jd} extras={null} />}
        />
      );

    case 'working':
      return (
        <Table
          turn="theirs"
          theirs={said(
            stage.job === 'plan' ? 'Interview preparation' : 'Next question',
            <>
              <TakingNotes label={workingText[stage.job]} />
              <ol className={pitch.steps} aria-live="polite" aria-label="Interviewer progress">
                {stage.steps.map((step, i) => (
                  <li key={i}>{step}</li>
                ))}
              </ol>
            </>,
          )}
          foot={stage.job === 'next' ? pace : null}
        >
          {stage.job === 'plan' || budget === null || budget.questionsAsked === 0 ? <DocNotes jd={jd} extras={extras} /> : null}
          <p>{stage.job === 'plan' ? 'The first question comes next.' : 'Your answer is recorded.'}</p>
        </Table>
      );

    case 'job-failed':
      return (
        <Table turn="yours" theirs={said(stage.job === 'plan' ? 'Interview preparation' : 'Next question')} foot={pace}>
          <ErrorNotice
            error={stage.error}
            title={stage.job === 'plan' ? 'The interview plan was not created' : 'The next question was not created'}
          />
          <p>Nothing was recorded. A new try starts a fresh request to the interviewer.</p>
          <div className="btn-row">
            <button type="button" className="btn btn--primary" onClick={() => void run(stage.job)}>
              Try again
            </button>
            <button type="button" className="btn" onClick={load}>
              Reload the attempt
            </button>
          </div>
        </Table>
      );

    case 'unavailable':
      return (
        <Table turn="yours" theirs={said('Interviewer status')} foot={pace}>
          <JudgmentUnavailable
            what={stage.job === 'plan' ? 'the interview cannot start yet' : 'the next question cannot be asked yet'}
            reason={stage.reason}
            fixes={stage.fixes}
          />
          <div className="btn-row">
            <button type="button" className="btn btn--primary" onClick={() => void run(stage.job)}>
              Try again
            </button>
            <Link to="/setup" className="btn">
              Open the setup checks
            </Link>
          </div>
        </Table>
      );

    case 'question':
      return (
        <QuestionPanel
          key={stage.turn.id}
          head={head}
          sessionId={id}
          turn={stage.turn}
          number={stage.number}
          budget={budget}
          opening={opening}
          focus={stage.focus}
          notes={stage.number === 1 ? <DocNotes jd={jd} extras={extras} /> : null}
          onClosed={closed}
          onEnd={() => void finish()}
          onStale={load}
        />
      );

    case 'between':
      return (
        <Table turn="yours" theirs={said('Next question')} foot={pace}>
          <p>Your answers so far are recorded. The interview continues with a new question.</p>
          <div className="btn-row">
            <button type="button" className="btn btn--primary" onClick={() => void run('next')}>
              Ask the next question
            </button>
            <button
              type="button"
              className="btn"
              onClick={() => {
                if (window.confirm('End the interview now? The evaluation starts and the interview cannot be continued.')) {
                  void finish();
                }
              }}
            >
              End interview
            </button>
          </div>
        </Table>
      );

    case 'ending':
      return (
        <Table turn={stage.error ? 'yours' : 'theirs'} theirs={said('Interview end')}>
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
        </Table>
      );
  }
}
