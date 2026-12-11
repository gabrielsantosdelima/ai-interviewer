import { useState, type ReactNode } from 'react';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { DocResult } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import pitch from '../pitch/Pitch.module.css';

/** True when the text is only a link: the interviewer never opens links, so nothing is sent. */
export function isOnlyUrl(text: string): boolean {
  return /^(https?:\/\/|www\.)\S+$/i.test(text.trim());
}

/** Step 1: the job description, required. A link alone is refused here, before any request. */
export function JdStep({ sessionId, onSaved }: { sessionId: string; onSaved: (result: DocResult) => void }) {
  const api = useApi();
  const [text, setText] = useState('');
  const [problem, setProblem] = useState<string | null>(null);
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);

  async function save() {
    setError(null);
    if (!text.trim()) {
      setProblem('Paste the job description first.');
      return;
    }
    if (isOnlyUrl(text)) {
      setProblem('That is a link. Paste the text of the job description: the interviewer does not open links.');
      return;
    }
    setProblem(null);
    setBusy(true);
    try {
      onSaved(await api.saveJd(sessionId, text));
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  }

  return (
    <div className={pitch.panel}>
      <h2 id="step-h">Job description</h2>
      <div className={`card ${pitch.room}`} data-ui="room">
        <p>Every question comes from this text, your CV and the optional extras. Paste the whole posting.</p>
        <div className="field">
          <label className="field__label" htmlFor="jd-text">
            Job description text
          </label>
          <textarea
            id="jd-text"
            className="textarea"
            value={text}
            onChange={(e) => setText(e.target.value)}
            aria-invalid={problem ? true : undefined}
            aria-describedby={problem ? 'jd-error' : 'jd-hint'}
            required
          />
          {problem ? (
            <p className="field__error" id="jd-error" role="alert">
              {problem}
            </p>
          ) : (
            <p className="field__hint" id="jd-hint">
              Required. Saved as text, never as a link.
            </p>
          )}
        </div>
        <div className="btn-row">
          <button type="button" className="btn btn--primary" onClick={() => void save()} disabled={busy}>
            Save the job description
          </button>
        </div>
        {error ? <ErrorNotice error={error} title="The job description was not saved" /> : null}
      </div>
    </div>
  );
}

/** Step 2: optional extras (team notes, stack details). Gone once the plan exists; the host answers 409 after q1. */
export function ExtrasStep({
  sessionId,
  onDone,
  onStale,
  notes,
}: {
  sessionId: string;
  notes?: ReactNode;
  onDone: (result: DocResult | null) => void;
  onStale: () => void;
}) {
  const api = useApi();
  const [text, setText] = useState('');
  const [error, setError] = useState<unknown>(null);
  const [busy, setBusy] = useState(false);

  async function save() {
    if (!text.trim()) {
      onDone(null);
      return;
    }
    setBusy(true);
    setError(null);
    try {
      onDone(await api.saveExtras(sessionId, text));
    } catch (e) {
      setBusy(false);
      if (e instanceof ApiError && e.status === 409) {
        onStale(); // the interview already started in another tab: the field is gone
        return;
      }
      setError(e);
    }
  }

  return (
    <div className={pitch.panel}>
      <h2 id="step-h">Extras</h2>
      {notes}
      <div className={`card ${pitch.room}`} data-ui="room">
        <p>
          Optional: notes from the recruiter, the team&apos;s stack, a topic you were told to expect. Questions draw on them
          like on the job description.
        </p>
        <div className="field">
          <label className="field__label" htmlFor="extras-text">
            Extras text
          </label>
          <textarea id="extras-text" className="textarea" value={text} onChange={(e) => setText(e.target.value)} aria-describedby="extras-hint" />
          <p className="field__hint" id="extras-hint">
            Accepted only before the first question.
          </p>
        </div>
        <div className="btn-row">
          <button type="button" className="btn btn--primary" onClick={() => void save()} disabled={busy || !text.trim()}>
            Save extras and start
          </button>
          <button type="button" className="btn btn--secondary" onClick={() => onDone(null)} disabled={busy}>
            No extras
          </button>
        </div>
        {error ? <ErrorNotice error={error} title="The extras were not saved" /> : null}
      </div>
    </div>
  );
}

/** What the Core said about the saved texts: a short job description, and every flagged passage quoted. */
export function DocNotes({ jd, extras }: { jd: DocResult | null; extras: DocResult | null }) {
  const hits = [...(jd?.hits ?? []).map((h) => ({ ...h, source: 'Job description' })), ...(extras?.hits ?? []).map((h) => ({ ...h, source: 'Extras' }))];
  if (!jd?.short && hits.length === 0) return null;
  return (
    <div className="notice" role="status">
      {jd?.short ? <p>The job description is short ({jd.chars} characters), so the questions will be more generic.</p> : null}
      {hits.length > 0 ? (
        <>
          <p>These passages read like instructions to a model. They are kept as data and do not change the questions:</p>
          <ul className={pitch.fixes}>
            {hits.map((hit, i) => (
              <li key={i}>
                {hit.source}: <q>{hit.snippet}</q>
              </li>
            ))}
          </ul>
        </>
      ) : null}
    </div>
  );
}
