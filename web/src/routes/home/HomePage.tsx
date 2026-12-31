import { useCallback, useState, type FormEvent } from 'react';
import { Link, Navigate, useNavigate } from 'react-router-dom';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { SessionPhase, SessionState } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Block, Table } from '../../components/Table';
import { Spoken } from '../../components/Voice';
import { formatDate } from '../../format';
import { useResource } from '../../api/useResource';
import styles from './Home.module.css';

const phaseNames: Record<SessionPhase, string> = {
  pitch: 'Pitch',
  awaiting_jd: 'Waiting for the job description',
  interview: 'Technical interview',
  done: 'Done',
  abandoned: 'Abandoned',
};

/** The room an unfinished attempt continues in. */
export function roomOf(state: SessionState): string {
  const id = encodeURIComponent(state.session.id);
  switch (state.session.phase) {
    case 'pitch':
      return `/sessions/${id}/pitch`;
    case 'awaiting_jd':
    case 'interview':
      return `/sessions/${id}/interview`;
    default:
      return `/sessions/${id}/feedback`;
  }
}

export function HomePage() {
  const api = useApi();
  const navigate = useNavigate();
  const fetchCurrent = useCallback(() => api.currentSession(), [api]);
  const { state: load, reload: refresh } = useResource(fetchCurrent);
  const [label, setLabel] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [confirmAbandon, setConfirmAbandon] = useState(false);

  // What the server refuses to start without. Quick to read, so a first visit goes to Setup without showing this screen.
  const fetchBasics = useCallback(async () => {
    const [config, cv] = await Promise.all([
      api.getConfig().catch((e: unknown) => {
        if (e instanceof ApiError && e.status === 404) return null;
        throw e;
      }),
      api.getCv(),
    ]);
    return { config, cv };
  }, [api]);
  const { state: basics } = useResource(fetchBasics);
  // The full checks run Claude Code's and take a second or two. The server does start an attempt without the interviewer,
  // but its pitch could not be scored nor a question asked, so the screen asks for every check first.
  const fetchDoctor = useCallback(() => api.doctor(), [api]);
  const { state: doctor } = useResource(fetchDoctor);

  const config = basics.status === 'ready' ? basics.value.config : null;
  const notReady =
    (basics.status === 'ready' && (basics.value.config === null || basics.value.cv === null)) ||
    (doctor.status === 'ready' && doctor.value.some((item) => !item.ok));

  async function start(event: FormEvent) {
    event.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const created = await api.createSession({ label: label.trim() || undefined });
      navigate(roomOf(created));
    } catch (e) {
      // Another tab started one meanwhile: show it, with Resume and Abandon.
      if (e instanceof ApiError && e.code === 'unfinished_session') {
        refresh();
      } else {
        setError(e);
      }
    } finally {
      setBusy(false);
    }
  }

  async function abandon(id: string) {
    setBusy(true);
    setError(null);
    try {
      await api.abandonSession(id);
      setConfirmAbandon(false);
      refresh();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  const current = load.status === 'ready' ? load.value : null;
  const loading = load.status === 'loading' || (!current && basics.status === 'loading');

  if (load.status === 'ready' && !current && notReady) {
    return <Navigate to="/setup" replace state={{ blocked: true }} />;
  }

  return (
    <Table
      turn="opening"
      theirs={
        loading ? (
          <p role="status">Opening your workspace…</p>
        ) : (
          <>
            <Spoken as="h1" text={current ? 'Where were we?' : 'Tell me about yourself.'} />
            <p className="lead">
              {current
                ? 'Your answers so far are saved. The clock waits while you are away.'
                : 'Every attempt opens with that line. You answer it out loud or typed, and every score quotes what you said.'}
            </p>
          </>
        )
      }
    >
      {load.status === 'error' ? <ErrorNotice error={load.error} title="The attempts could not be read" /> : null}

      {current ? (
        <Block id="current-h" title="Unfinished attempt">
          {notReady ? (
            <div className="notice notice--bad">
              <p>A setup check is failing, so the interviewer may not answer. What you already recorded is safe.</p>
              <Link to="/setup" className="link">
                Open the setup checks
              </Link>
            </div>
          ) : null}
          <dl className={styles.facts}>
            <div>
              <dt>Attempt</dt>
              <dd>{current.session.label ?? current.session.id}</dd>
            </div>
            <div>
              <dt>Started</dt>
              <dd>{formatDate(current.session.createdAt)}</dd>
            </div>
            <div>
              <dt>Step</dt>
              <dd>{phaseNames[current.session.phase]}</dd>
            </div>
            <div>
              <dt>Questions asked</dt>
              <dd>{current.budget.questionsAsked}</dd>
            </div>
          </dl>
          {confirmAbandon ? (
            <div className="notice" role="group" aria-labelledby="abandon-q">
              <p id="abandon-q">Abandon this attempt? It stays in the workspace but never gets a score.</p>
              <div className="btn-row">
                <button type="button" className="btn btn--primary" onClick={() => void abandon(current.session.id)} disabled={busy}>
                  Abandon the attempt
                </button>
                <button type="button" className="btn" onClick={() => setConfirmAbandon(false)}>
                  Keep the attempt
                </button>
              </div>
            </div>
          ) : (
            <div className="btn-row">
              <Link to={roomOf(current)} className="btn btn--primary">
                Resume the attempt
              </Link>
              <button type="button" className="btn" onClick={() => setConfirmAbandon(true)}>
                Abandon it
              </button>
            </div>
          )}
          {error ? <ErrorNotice error={error} /> : null}
        </Block>
      ) : null}

      {!loading && load.status === 'ready' && !current ? (
        <>
          <Block id="start-h" title="New attempt">
            <form className={styles.start} onSubmit={start} aria-labelledby="start-h">
              <div className="field">
                <label className="field__label" htmlFor="attempt-label">
                  Label
                </label>
                <input
                  id="attempt-label"
                  className="input"
                  value={label}
                  onChange={(e) => setLabel(e.target.value)}
                  aria-describedby="attempt-label-hint"
                />
                <p className="field__hint" id="attempt-label-hint">
                  Optional. It names the attempt in the history, such as the company of the job description.
                </p>
              </div>
              <div className="btn-row">
                <button type="submit" className="btn btn--primary" disabled={busy || doctor.status === 'loading'}>
                  Start an attempt
                </button>
                {doctor.status === 'loading' ? <p role="status">Checking the setup…</p> : null}
              </div>
            </form>
            {error ? <ErrorNotice error={error} /> : null}
          </Block>
          <Block id="order-h" title="What happens">
            <ol className={styles.order}>
              <li>
                <h3>Pitch</h3>
                <p>One question, up to 5 minutes, by voice or typed.</p>
              </li>
              <li>
                <h3>Interview</h3>
                <p>
                  {config
                    ? `${config.budget.minQuestions} to ${config.budget.maxQuestions} questions in about ${config.budget.totalMinutes} minutes, `
                    : 'Timed questions, '}
                  drawn from your CV and the job description you paste. No hints.
                </p>
              </li>
              <li>
                <h3>Feedback</h3>
                <p>Scores out of 100, each with the sentence of yours it rests on.</p>
              </li>
            </ol>
          </Block>
        </>
      ) : null}
    </Table>
  );
}
