import { useCallback, useEffect, useRef, useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { DoctorItem, EvaluationView, ProblemIssue, Turn, TurnPhase } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Table } from '../../components/Table';
import { TakingNotes } from '../../components/Voice';
import styles from './Pitch.module.css';

type Phase =
  | { kind: 'ready' }
  | { kind: 'running'; steps: string[] }
  | { kind: 'unavailable'; reason: string; fixes: DoctorItem[] }
  | { kind: 'rejected'; detail: string; issues: ProblemIssue[] }
  | { kind: 'failed'; error: unknown };

/**
 * Starts the evaluation job of a phase and follows it over SSE until the Core stored a score. The pitch shows its recorded
 * answer; the interview (feedback screen) has none to show.
 */
export function EvaluationPanel({
  head,
  sessionId,
  phase: subject = 'pitch',
  turn,
  autoStart,
  onResult,
  onLost,
}: {
  head: ReactNode;
  sessionId: string;
  phase?: TurnPhase;
  turn?: Turn;
  autoStart: boolean;
  onResult: (view: EvaluationView) => void;
  onLost: () => void;
}) {
  const api = useApi();
  const [phase, setPhase] = useState<Phase>({ kind: 'ready' });
  const unwatch = useRef<(() => void) | null>(null);
  const started = useRef(false);

  const unavailable = useCallback(
    async (reason: string) => {
      let fixes: DoctorItem[];
      try {
        fixes = (await api.doctor()).filter((item) => !item.ok);
      } catch {
        fixes = [];
      }
      setPhase({ kind: 'unavailable', reason, fixes });
    },
    [api],
  );

  const start = useCallback(async () => {
    unwatch.current?.();
    setPhase({ kind: 'running', steps: ['Starting the evaluation.'] });
    let jobId: string;
    try {
      jobId = (await api.evaluate(sessionId, subject)).jobId;
    } catch (e) {
      if (e instanceof ApiError && e.code === 'judgment_unavailable') {
        await unavailable(e.detail);
      } else if (e instanceof ApiError && e.status === 409 && /already evaluated/i.test(e.detail)) {
        onLost(); // another tab finished it: reload from the Core
      } else {
        setPhase({ kind: 'failed', error: e });
      }
      return;
    }
    unwatch.current = api.watchJob(jobId, {
      onEvent: (event) => {
        if (event.event === 'status') {
          setPhase((p) => (p.kind === 'running' ? { kind: 'running', steps: [...p.steps, event.data.message] } : p));
        } else if (event.event === 'result') {
          api.getEvaluation(sessionId, subject).then(
            (view) => (view ? onResult(view) : onLost()),
            (error: unknown) => setPhase({ kind: 'failed', error }),
          );
        } else if (event.event === 'error') {
          if (event.data.code === 'judgment_unavailable') {
            void unavailable(event.data.detail);
          } else if (event.data.code === 'validation') {
            setPhase({ kind: 'rejected', detail: event.data.detail, issues: event.data.issues });
          } else {
            setPhase({
              kind: 'failed',
              error: new ApiError({ status: 0, code: event.data.code, detail: event.data.detail, issues: event.data.issues }),
            });
          }
        }
      },
      onLost,
    });
  }, [api, sessionId, subject, onResult, onLost, unavailable]);

  useEffect(() => {
    if (autoStart && !started.current) {
      started.current = true;
      void start();
    }
  }, [autoStart, start]);

  useEffect(() => () => unwatch.current?.(), []);

  return (
    <Table
      turn={phase.kind === 'running' ? 'theirs' : 'yours'}
      theirs={
        <>
          {head}
          <h2>{subject === 'pitch' ? 'Pitch' : 'Interview'} evaluation</h2>
          {phase.kind === 'running' ? (
            <>
              <TakingNotes label={`Scoring the ${subject} against the rubric. This can take a few minutes.`} />
              <ol className={styles.steps} aria-live="polite" aria-label="Evaluation progress">
                {phase.steps.map((step, i) => (
                  <li key={i}>{step}</li>
                ))}
              </ol>
            </>
          ) : null}
        </>
      }
    >
        {turn ? (
          <div className={styles.answered}>
            <p className="field__label">Your recorded answer</p>
            <p className={styles.answerText}>{turn.answer}</p>
          </div>
        ) : null}

        {phase.kind === 'ready' ? (
          <div className={styles.block}>
            <p>
              {subject === 'pitch' ? 'Your answer is recorded.' : 'Your answers are recorded.'} The {subject} is not scored yet.
            </p>
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={() => void start()}>
                Evaluate the {subject}
              </button>
            </div>
          </div>
        ) : null}

        {phase.kind === 'running' && !turn ? <p>Your answers are recorded. The scores open here when they are ready.</p> : null}

        {phase.kind === 'unavailable' ? (
          <div className={styles.block}>
            <div className="notice notice--bad" role="alert">
              <p>The evaluator is not available, so the {subject} cannot be scored yet.{' '}
                {subject === 'pitch' ? 'Your answer is saved.' : 'Your answers are saved.'}</p>
              <p>{phase.reason}</p>
            </div>
            {phase.fixes.length > 0 ? (
              <ul className={styles.fixes} aria-label="Fixes from the workspace checks">
                {phase.fixes.map((item) => (
                  <li key={item.id}>
                    {item.message}
                    {item.fix ? (
                      <>
                        : <code>{item.fix}</code>
                      </>
                    ) : null}
                  </li>
                ))}
              </ul>
            ) : null}
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={() => void start()}>
                Retry evaluation
              </button>
              <Link to="/setup" className="btn">
                Open the setup checks
              </Link>
            </div>
          </div>
        ) : null}

        {phase.kind === 'rejected' ? (
          <div className={styles.block}>
            <div className="notice notice--bad" role="alert">
              <p>
                The evaluation did not pass the Core&apos;s checks after 2 corrections. Your answer is saved and the
                attempt stays in the {subject}.
              </p>
              <p>{phase.detail}</p>
              {phase.issues.length > 0 ? (
                <ul>
                  {phase.issues.map((issue, i) => (
                    <li key={i}>
                      <code>{issue.path}</code>: {issue.message}
                    </li>
                  ))}
                </ul>
              ) : null}
            </div>
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={() => void start()}>
                Retry evaluation
              </button>
            </div>
          </div>
        ) : null}

        {phase.kind === 'failed' ? (
          <div className={styles.block}>
            <ErrorNotice error={phase.error} title="The evaluation stopped" />
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={() => void start()}>
                Retry evaluation
              </button>
            </div>
          </div>
        ) : null}
    </Table>
  );
}
