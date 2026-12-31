import { useEffect, useRef, useState, type ReactNode } from 'react';
import { useApi } from '../../api/ApiContext';
import type { AppConfig, Turn, VoiceCapture } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Table } from '../../components/Table';
import { Spoken } from '../../components/Voice';
import { clearDraft, loadDraft, saveDraft } from '../../voice/draft';
import { clock, idleState, LIMIT_SECONDS, Recorder, type RecorderState, type ReviewNotice } from '../../voice/recording';
import { speechLang } from '../../voice/speechRecognizer';
import { speechConsentNotice, voiceUnsupportedNote } from '../../voice/support';
import { useVoiceEnv } from '../../voice/VoiceContext';
import { Cadence, type Beat } from './Cadence';
import { isStale } from './PitchPage';
import styles from './Pitch.module.css';

/** The room's answer states around the recorder: consent before the first recording, and typing at any time. */
type Mode = { kind: 'voice' } | { kind: 'consent' } | { kind: 'typing' };

const reviewNotices: Record<ReviewNotice, string> = {
  network: "The speech service stopped answering, so the recording stopped. The text recognized so far is below.",
  'no-speech': 'No speech was recognized. Record again, or type your answer in the box.',
  interrupted: 'The browser ended the recording early. The text recognized so far is below.',
  limit: 'The recording reached the 5:00 limit and stopped.',
};

function MicGlyph() {
  return (
    <svg className={styles.glyph} viewBox="0 0 16 16" aria-hidden="true" focusable="false">
      <rect x="5.5" y="1.5" width="5" height="8.5" rx="2.5" fill="currentColor" />
      <path d="M3 7.5a5 5 0 0 0 10 0M8 12.5v2.5" fill="none" stroke="currentColor" strokeWidth="1.5" strokeLinecap="round" />
    </svg>
  );
}

function StopGlyph() {
  return (
    <svg className={styles.glyph} viewBox="0 0 16 16" aria-hidden="true" focusable="false">
      <rect x="3" y="3" width="10" height="10" rx="1" fill="currentColor" />
    </svg>
  );
}

export function AnswerPanel({
  head,
  sessionId,
  turn,
  config,
  language,
  onConfig,
  onAnswered,
  onStale,
}: {
  head: ReactNode;
  sessionId: string;
  turn: Turn;
  config: AppConfig;
  language: string;
  onConfig: (config: AppConfig) => void;
  onAnswered: (turn: Turn) => void;
  onStale: () => void;
}) {
  const api = useApi();
  const env = useVoiceEnv();
  const voiceOn = env.supported && config.voice.enabled;
  const [draft] = useState(() => loadDraft(sessionId, turn.id));
  const preset = env.preset;

  const [mode, setMode] = useState<Mode>(() => {
    if (!voiceOn || draft?.mode === 'typed') return { kind: 'typing' };
    if (preset?.state === 'consent') return { kind: 'consent' };
    return { kind: 'voice' };
  });
  const [rec, setRec] = useState<RecorderState>(() => {
    if (preset?.state === 'review') return { kind: 'review', raw: preset.raw, seconds: preset.seconds, notice: null };
    if (draft?.mode === 'voice' && draft.raw !== undefined && draft.seconds) {
      return { kind: 'review', raw: draft.raw, seconds: draft.seconds, notice: null };
    }
    return idleState;
  });
  const [text, setText] = useState(() => (preset?.state === 'review' ? preset.raw : (draft?.text ?? '')));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const recorder = useRef<Recorder | null>(null);
  const [beats, setBeats] = useState<Beat[]>([]);
  const heard = useRef(0);

  useEffect(() => {
    const r = new Recorder(
      () => env.createRecognizer(speechLang(language)),
      (state) => {
        setRec(state);
        if (state.kind === 'review') setText(state.raw);
        if (state.kind === 'listening') {
          const words = `${state.finals} ${state.interim}`.split(/\s+/).filter(Boolean).length;
          const fresh = words - heard.current;
          heard.current = words;
          if (fresh > 0) setBeats((all) => [...all, { at: state.elapsed, words: fresh }]);
        }
      },
    );
    recorder.current = r;
    return () => r.dispose();
  }, [env, language]);

  // Keep the unsent answer in sessionStorage, per turn.
  useEffect(() => {
    if (mode.kind === 'typing') {
      saveDraft(sessionId, turn.id, { mode: 'typed', text });
    } else if (rec.kind === 'review') {
      saveDraft(sessionId, turn.id, { mode: 'voice', text, raw: rec.raw, seconds: rec.seconds });
    }
  }, [mode, rec, text, sessionId, turn.id]);

  function startRecorder() {
    env.speaker?.cancel();
    heard.current = 0;
    setBeats([]);
    setMode({ kind: 'voice' });
    recorder.current?.start();
  }

  function record() {
    setError(null);
    if (!config.voice.cloudSpeechConsent) {
      setMode({ kind: 'consent' }); // never start() without consent
      return;
    }
    startRecorder();
  }

  async function allowAndRecord() {
    setBusy(true);
    setError(null);
    try {
      const saved = await api.putConfig({ ...config, voice: { ...config.voice, cloudSpeechConsent: true } });
      onConfig(saved);
      startRecorder();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  function typeInstead() {
    const captured = rec.kind === 'review' ? text : rec.kind === 'error' ? rec.captured : (recorder.current?.captured ?? '');
    recorder.current?.reset();
    setText((current) => captured || current);
    setMode({ kind: 'typing' });
    setError(null);
  }

  function recordInstead() {
    if (text.trim() && !window.confirm('Discard the typed answer and record instead?')) return;
    setText('');
    recorder.current?.reset();
    setMode({ kind: 'voice' });
  }

  async function submit() {
    setBusy(true);
    setError(null);
    let voice: VoiceCapture | undefined;
    if (mode.kind === 'voice' && rec.kind === 'review' && rec.raw.trim()) {
      voice = { rawTranscript: rec.raw.trim(), audioSeconds: rec.seconds, engine: 'web-speech' };
    }
    try {
      const result = await api.answerTurn(sessionId, turn.id, voice ? { text, voice } : { text });
      clearDraft(sessionId, turn.id);
      onAnswered(result.turn);
    } catch (e) {
      if (isStale(e)) {
        onStale();
        return;
      }
      setError(e);
      setBusy(false);
    }
  }

  const listening = mode.kind === 'voice' && rec.kind === 'listening';
  const reviewing = mode.kind === 'voice' && rec.kind === 'review';

  return (
    <Table
      turn={listening ? 'speaking' : 'yours'}
      theirs={
        <>
          {head}
          <h2 className="visually-hidden">Pitch question</h2>
          <Spoken text={turn.question} testId="question" />
        </>
      }
    >
        {!env.supported ? <p className="notice">{voiceUnsupportedNote}</p> : null}
        {env.supported && !config.voice.enabled ? (
          <p className="notice">Voice answers are off in Setup, so the pitch is typed.</p>
        ) : null}

        {mode.kind === 'consent' ? (
          <div className={styles.block} role="group" aria-labelledby="consent-h">
            <h3 id="consent-h">Speech service consent</h3>
            <p className="notice">{speechConsentNotice}</p>
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={() => void allowAndRecord()} disabled={busy}>
                <MicGlyph />
                Allow and record
              </button>
              <button type="button" className="btn" onClick={typeInstead}>
                Type instead
              </button>
            </div>
          </div>
        ) : null}

        {mode.kind === 'voice' && rec.kind === 'idle' ? (
          <div className={styles.block}>
            {rec.tooShort ? (
              <p className="notice" role="status">
                That recording was under 3 seconds, so it was discarded. Record your answer again.
              </p>
            ) : (
              <p className="lead">Up to {clock(LIMIT_SECONDS)} of speech. You can read and edit the text before you submit it.</p>
            )}
            <Cadence beats={[]} elapsed={0} limit={LIMIT_SECONDS} />
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={record}>
                <MicGlyph />
                Start recording
              </button>
              <button type="button" className="btn" onClick={typeInstead}>
                Type instead
              </button>
            </div>
          </div>
        ) : null}

        {listening && rec.kind === 'listening' ? (
          <div className={styles.block}>
            <p className={styles.recLine}>
              <span className={styles.timer} data-testid="timer">
                {clock(rec.elapsed)}
              </span>
              <span>of {clock(LIMIT_SECONDS)}</span>
              <span className={`status ${styles.recording}`}>{rec.stopping ? 'Finishing' : 'Recording'}</span>
            </p>
            <Cadence beats={beats} elapsed={rec.elapsed} limit={LIMIT_SECONDS} />
            {rec.warning ? (
              <p className="notice" role="status">
                30 seconds left. The recording stops at {clock(LIMIT_SECONDS)}.
              </p>
            ) : null}
            <div className={styles.live} data-testid="live-text" aria-label="Recognized so far">
              {rec.finals ? <span>{rec.finals}</span> : null}
              {rec.finals && rec.interim ? ' ' : null}
              {rec.interim ? (
                <span className={styles.interim} data-testid="interim">
                  {rec.interim}
                </span>
              ) : null}
              {!rec.finals && !rec.interim ? <span className="meta">Listening…</span> : null}
            </div>
            <div className="btn-row">
              <button
                type="button"
                className="btn btn--primary"
                onClick={() => recorder.current?.stop()}
                disabled={rec.stopping}
              >
                <StopGlyph />
                Stop recording
              </button>
              <button type="button" className="btn" onClick={typeInstead}>
                Type instead
              </button>
            </div>
          </div>
        ) : null}

        {mode.kind === 'voice' && rec.kind === 'error' ? (
          <div className={styles.block}>
            <div className="notice notice--bad" role="alert">
              {rec.error === 'no-mic' ? (
                <p>No microphone found. Connect one and try again, or type your answer.</p>
              ) : (
                <p>
                  The browser blocked the microphone. Allow it for this page in the site settings (the icon at the left
                  of the address bar), then try again. Nothing was recorded.
                </p>
              )}
            </div>
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={record}>
                Try again
              </button>
              <button type="button" className="btn" onClick={typeInstead}>
                Type instead
              </button>
            </div>
          </div>
        ) : null}

        {reviewing && rec.kind === 'review' ? (
          <div className={styles.block}>
            {rec.notice ? (
              <p className="notice" role="status">
                {reviewNotices[rec.notice]}
              </p>
            ) : null}
            <p>Fix what the browser misheard. The answer is recorded exactly as it reads in the box.</p>
            <div className="field">
              <label className="field__label" htmlFor="pitch-answer">
                Your answer
              </label>
              <textarea
                id="pitch-answer"
                className="textarea textarea--answer"
                value={text}
                onChange={(e) => setText(e.target.value)}
                aria-describedby="pitch-answer-hint"
              />
              <p className="field__hint" id="pitch-answer-hint">
                Recording length {clock(rec.seconds)}
              </p>
            </div>
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={() => void submit()} disabled={busy}>
                Submit answer
              </button>
              <button type="button" className="btn" onClick={record} disabled={busy}>
                Record again
              </button>
              <button type="button" className="btn" onClick={typeInstead} disabled={busy}>
                Type instead
              </button>
            </div>
          </div>
        ) : null}

        {mode.kind === 'typing' ? (
          <div className={styles.block}>
            <div className="field">
              <label className="field__label" htmlFor="pitch-answer">
                Your answer
              </label>
              <textarea
                id="pitch-answer"
                className="textarea textarea--answer"
                value={text}
                onChange={(e) => setText(e.target.value)}
                aria-describedby="pitch-answer-hint"
              />
              <p className="field__hint" id="pitch-answer-hint">
                Recorded exactly as typed
              </p>
            </div>
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={() => void submit()} disabled={busy}>
                Submit answer
              </button>
              {voiceOn ? (
                <button type="button" className="btn" onClick={recordInstead} disabled={busy}>
                  Record instead
                </button>
              ) : null}
            </div>
          </div>
        ) : null}

        {error ? <ErrorNotice error={error} title="The answer was not recorded" /> : null}
    </Table>
  );
}
