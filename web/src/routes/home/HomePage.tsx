import { useCallback, useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { SessionPhase, SessionState } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Section } from '../../components/Section';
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

  return (
    <>
      <Section labelledBy="attempt-h" head>
        <h1 id="attempt-h">Interview attempt</h1>
        <p className="lead">An attempt is a pitch, then a timed technical interview, then feedback, in that order.</p>
        {load.status === 'loading' ? <p>Looking for an unfinished attempt…</p> : null}
        {load.status === 'error' ? <ErrorNotice error={load.error} /> : null}
      </Section>

      {load.status === 'ready' && load.value ? (
        <Section labelledBy="current-h">
          <h2 id="current-h">Unfinished attempt</h2>
          <div className={`card ${styles.card}`}>
          <dl className={styles.facts}>
            <div>
              <dt>Attempt</dt>
              <dd>{load.value.session.label ?? load.value.session.id}</dd>
            </div>
            <div>
              <dt>Started</dt>
              <dd>{formatDate(load.value.session.createdAt)}</dd>
            </div>
            <div>
              <dt>Step</dt>
              <dd>{phaseNames[load.value.session.phase]}</dd>
            </div>
            <div>
              <dt>Questions asked</dt>
              <dd>{load.value.budget.questionsAsked}</dd>
            </div>
          </dl>
          {confirmAbandon ? (
            <div className="notice" role="group" aria-labelledby="abandon-q">
              <p id="abandon-q">Abandon this attempt? It stays in the workspace but never gets a score.</p>
              <div className="btn-row">
                <button type="button" className="btn btn--primary" onClick={() => abandon(load.value!.session.id)} disabled={busy}>
                  Abandon the attempt
                </button>
                <button type="button" className="btn btn--secondary" onClick={() => setConfirmAbandon(false)}>
                  Keep the attempt
                </button>
              </div>
            </div>
          ) : (
            <div className="btn-row">
              <Link to={roomOf(load.value)} className="btn btn--primary">
                Resume the attempt
              </Link>
              <button type="button" className="btn btn--secondary" onClick={() => setConfirmAbandon(true)}>
                Abandon it
              </button>
            </div>
          )}
          </div>
          {error ? <ErrorNotice error={error} /> : null}
        </Section>
      ) : null}

      {load.status === 'ready' && !load.value ? (
        <Section labelledBy="start-h">
          <h2 id="start-h">New attempt</h2>
          <form className={`card ${styles.card}`} onSubmit={start} aria-labelledby="start-h">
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
            <button type="submit" className="btn btn--primary" disabled={busy}>
              Start an attempt
            </button>
          </div>
          </form>
          {error ? <ErrorNotice error={error} /> : null}
        </Section>
      ) : null}
    </>
  );
}
