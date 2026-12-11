import { useCallback, useEffect, useRef, useState } from 'react';
import { Link, useParams } from 'react-router-dom';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { AppConfig, EvaluationView, SessionState, Turn } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Section } from '../../components/Section';
import { speechLang } from '../../voice/speechRecognizer';
import { useVoiceEnv } from '../../voice/VoiceContext';
import { AnswerPanel } from './AnswerPanel';
import { EvaluationPanel } from './EvaluationPanel';
import { PitchResult } from './PitchResult';
import styles from './Pitch.module.css';

/** What the room shows, rebuilt from the Core's state only (session phase, the p1 turn, the stored evaluation). */
type Stage =
  | { kind: 'loading' }
  | { kind: 'failed'; error: unknown }
  | { kind: 'gone'; phase: string }
  | { kind: 'answer'; turn: Turn }
  | { kind: 'evaluate'; turn: Turn; autoStart: boolean }
  | { kind: 'result'; evaluation: EvaluationView };

interface Loaded {
  state: SessionState;
  config: AppConfig;
}

export function PitchPage() {
  const { id = '' } = useParams();
  const api = useApi();
  const env = useVoiceEnv();
  const [loaded, setLoaded] = useState<Loaded | null>(null);
  const [stage, setStage] = useState<Stage>({ kind: 'loading' });
  const spoken = useRef(false);

  // Rebuilds the room from the Core's state only: the session, a resume, the config, then p1 or the evaluation.
  const fetchState = useCallback(async (): Promise<{ loaded: Loaded | null; stage: Stage }> => {
    try {
      const state = await api.getSession(id);
      if (state.session.phase === 'pitch' || state.session.phase === 'awaiting_jd' || state.session.phase === 'interview') {
        // A gap of 5 minutes or more becomes a pause: the Core decides; the room only asks.
        state.session = await api.resumeSession(id);
      }
      const config = await api.getConfig();
      const loaded = { state, config };
      if (state.session.phase === 'pitch') {
        const turn = await api.pitchQuestion(id); // recorded before it is shown (or the existing p1)
        return { loaded, stage: turn.answeredAt ? { kind: 'evaluate', turn, autoStart: false } : { kind: 'answer', turn } };
      }
      const evaluation = await api.getEvaluation(id, 'pitch');
      return { loaded, stage: evaluation ? { kind: 'result', evaluation } : { kind: 'gone', phase: state.session.phase } };
    } catch (error) {
      return { loaded: null, stage: { kind: 'failed', error } };
    }
  }, [api, id]);

  const apply = useCallback((result: { loaded: Loaded | null; stage: Stage }) => {
    if (result.loaded) setLoaded(result.loaded);
    setStage(result.stage);
  }, []);

  useEffect(() => {
    let live = true;
    fetchState().then((result) => {
      if (live) apply(result);
    });
    return () => {
      live = false;
    };
  }, [fetchState, apply]);

  const load = useCallback(() => {
    setStage({ kind: 'loading' });
    void fetchState().then(apply);
  }, [fetchState, apply]);

  // Speak the question once, only after the Core recorded it (stage 'answer' exists only then).
  const language = loaded?.state.session.language ?? 'en';
  const voice = loaded?.config.voice;
  const questionText = stage.kind === 'answer' ? stage.turn.question : null;
  useEffect(() => {
    if (!questionText || !voice || spoken.current) return;
    spoken.current = true;
    if (voice.enabled && voice.speakQuestions && env.speaker && !env.preset) {
      env.speaker.speak(questionText, speechLang(language), voice.cloudSpeechConsent);
    }
  }, [questionText, voice, env, language]);

  useEffect(() => () => env.speaker?.cancel(), [env]);

  const label = loaded?.state.session.label ?? id;

  const stepHeading: Record<Stage['kind'], string> = {
    loading: 'state-h',
    failed: 'state-h',
    gone: 'state-h',
    answer: 'question-h',
    evaluate: 'eval-h',
    result: 'result-h',
  };

  const headAction: Partial<Record<typeof stage.kind, string>> = {
    answer: 'Go to the question',
    evaluate: 'Go to the evaluation',
    result: 'Go to the score',
  };

  return (
    <>
      <Section labelledBy="pitch-h" head>
        <h1 id="pitch-h">Pitch</h1>
        <p className="lead">
          The first part of attempt <span className={styles.attempt}>{label}</span>: answer one question in up to five
          minutes, by voice or typed. The score comes after you submit.
        </p>
        {headAction[stage.kind] ? (
          <div className="btn-row">
            <a className="btn btn--secondary" href={`#${stepHeading[stage.kind]}`}>
              {headAction[stage.kind]}
            </a>
          </div>
        ) : null}
      </Section>

      <Section labelledBy={stepHeading[stage.kind]}>
        {stage.kind === 'loading' ? (
          <>
            <h2 id="state-h" className="visually-hidden">
              Pitch state
            </h2>
            <p role="status">Loading the attempt…</p>
          </>
        ) : null}

        {stage.kind === 'failed' ? (
          <>
            <h2 id="state-h">Attempt not loaded</h2>
            <ErrorNotice error={stage.error} />
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={load}>
                Try again
              </button>
            </div>
          </>
        ) : null}

        {stage.kind === 'gone' ? (
          <>
            <h2 id="state-h">No pitch score</h2>
            <p>
              {stage.phase === 'abandoned'
                ? 'This attempt was abandoned, so its pitch is not scored.'
                : 'This attempt has no stored pitch evaluation.'}
            </p>
            <Link to="/" className="link link--block">
              Go to the attempt
            </Link>
          </>
        ) : null}

        {stage.kind === 'answer' && loaded ? (
          <AnswerPanel
            sessionId={id}
            turn={stage.turn}
            config={loaded.config}
            language={language}
            onConfig={(config) => setLoaded({ ...loaded, config })}
            onAnswered={(turn) => setStage({ kind: 'evaluate', turn, autoStart: true })}
            onStale={load}
          />
        ) : null}

        {stage.kind === 'evaluate' ? (
          <EvaluationPanel
            sessionId={id}
            turn={stage.turn}
            autoStart={stage.autoStart}
            onResult={(evaluation) => setStage({ kind: 'result', evaluation })}
            onLost={load}
          />
        ) : null}

        {stage.kind === 'result' ? <PitchResult sessionId={id} view={stage.evaluation} /> : null}
        <div className="btn-row">
          <Link to="/" className="btn btn--secondary">
            Back to the start
          </Link>
        </div>
      </Section>
    </>
  );
}

/** True for the Core's "already answered" or "not open" guard: another tab moved on, so the room reloads. */
export function isStale(error: unknown): boolean {
  return error instanceof ApiError && error.status === 409 && /already answered|not open/i.test(error.detail);
}
