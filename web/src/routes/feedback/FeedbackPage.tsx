import { useCallback, useEffect, useState } from 'react';
import { Link, useLocation, useNavigate, useParams } from 'react-router-dom';
import { useApi } from '../../api/ApiContext';
import type { EvaluationView, HistoryRow, InterviewPlan, ReportView, SessionState, Turn } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Section } from '../../components/Section';
import pitch from '../pitch/Pitch.module.css';
import { EvaluationPanel } from '../pitch/EvaluationPanel';
import { FeedbackReport } from './FeedbackReport';

export interface FeedbackData {
  state: SessionState;
  interview: EvaluationView;
  pitch: EvaluationView | null;
  row: HistoryRow | null;
  turns: Turn[];
  plan: InterviewPlan | null;
  report: ReportView | null;
}

type Stage =
  | { kind: 'loading' }
  | { kind: 'failed'; error: unknown }
  | { kind: 'not-ready'; phase: string }
  | { kind: 'evaluate'; autoStart: boolean }
  | { kind: 'report'; data: FeedbackData };

/**
 * The feedback screen: the interview evaluation (started here when the room just ended), then every number of the
 * attempt as the API sent it. The UI never computes, rounds or adjusts a score.
 */
export function FeedbackPage() {
  const { id = '' } = useParams();
  const api = useApi();
  const location = useLocation();
  const navigate = useNavigate();
  const [stage, setStage] = useState<Stage>({ kind: 'loading' });
  const [label, setLabel] = useState<string | null>(null);
  // Only the room's own hand-off starts the evaluation by itself; a reload or a second tab shows the button instead,
  // since another tab may already be running it.
  const [autoStart] = useState(() => (location.state as { evaluate?: boolean } | null)?.evaluate === true);

  useEffect(() => {
    if (autoStart) navigate(location.pathname, { replace: true, state: null });
  }, [autoStart, navigate, location.pathname]);

  const details = useCallback(
    async (state: SessionState, interview: EvaluationView): Promise<FeedbackData> => {
      const [pitchView, history, turns, plan, report] = await Promise.all([
        api.getEvaluation(id, 'pitch'),
        api.history().catch(() => null),
        api.getTranscript(id),
        api.getPlan(id),
        api.getReport(id).catch(() => null),
      ]);
      const row = history?.entries.find((e) => e.id === id) ?? null;
      return { state, interview, pitch: pitchView, row, turns, plan, report };
    },
    [api, id],
  );

  const fetchStage = useCallback(
    async (start: boolean): Promise<{ stage: Stage; label: string | null }> => {
      try {
        const state = await api.getSession(id);
        const label = state.session.label ?? id;
        const interview = await api.getEvaluation(id, 'interview');
        if (interview) return { label, stage: { kind: 'report', data: await details(state, interview) } };
        if (state.session.phase === 'interview') return { label, stage: { kind: 'evaluate', autoStart: start } };
        return { label, stage: { kind: 'not-ready', phase: state.session.phase } };
      } catch (error) {
        return { label: null, stage: { kind: 'failed', error } };
      }
    },
    [api, id, details],
  );

  useEffect(() => {
    let live = true;
    void fetchStage(autoStart).then((next) => {
      if (!live) return;
      if (next.label) setLabel(next.label);
      setStage(next.stage);
    });
    return () => {
      live = false;
    };
  }, [fetchStage, autoStart]);

  const reload = useCallback(() => {
    setStage({ kind: 'loading' });
    void fetchStage(false).then((next) => {
      if (next.label) setLabel(next.label);
      setStage(next.stage);
    });
  }, [fetchStage]);

  const onResult = useCallback(
    (view: EvaluationView) => {
      void api
        .getSession(id)
        .then((state) => details(state, view))
        .then(
          (data) => setStage({ kind: 'report', data }),
          (error: unknown) => setStage({ kind: 'failed', error }),
        );
    },
    [api, id, details],
  );

  return (
    <>
      <Section labelledBy="feedback-h" head>
        <h1 id="feedback-h">Interview feedback</h1>
        <p className="lead">
          Scores, fixes and the full transcript of attempt <span className={pitch.attempt}>{label ?? id}</span>, from the
          evaluation the Core accepted.
        </p>
        {stage.kind === 'report' || stage.kind === 'evaluate' ? (
          <div className="btn-row">
            <a className="btn btn--secondary" href={stage.kind === 'report' ? '#scores-h' : '#eval-h'}>
              {stage.kind === 'report' ? 'Go to the scores' : 'Go to the evaluation'}
            </a>
          </div>
        ) : null}
      </Section>

      {stage.kind === 'report' ? (
        <FeedbackReport sessionId={id} data={stage.data} />
      ) : (
        <Section labelledBy={stage.kind === 'evaluate' ? 'eval-h' : 'state-h'}>
          {stage.kind === 'loading' ? (
            <>
              <h2 id="state-h" className="visually-hidden">
                Feedback state
              </h2>
              <p role="status">Loading the attempt…</p>
            </>
          ) : null}

          {stage.kind === 'failed' ? (
            <>
              <h2 id="state-h">Feedback not loaded</h2>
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
              <h2 id="state-h">No interview score</h2>
              <p>
                {stage.phase === 'abandoned'
                  ? 'This attempt was abandoned, so it has no feedback.'
                  : 'The feedback opens once the interview has ended.'}
              </p>
              <Link
                to={stage.phase === 'abandoned' ? '/' : `/sessions/${encodeURIComponent(id)}/interview`}
                className="link link--block"
              >
                {stage.phase === 'abandoned' ? 'Go to the attempt' : 'Go to the interview'}
              </Link>
            </>
          ) : null}

          {stage.kind === 'evaluate' ? (
            <EvaluationPanel sessionId={id} phase="interview" autoStart={stage.autoStart} onResult={onResult} onLost={reload} />
          ) : null}
        </Section>
      )}
    </>
  );
}
