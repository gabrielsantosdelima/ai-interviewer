import { useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { useApi } from '../../api/ApiContext';
import type { Evidence, EvaluationView } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import styles from './Pitch.module.css';

const sourceNames: Record<Evidence['source'], string> = {
  answer: 'Your answer',
  cv: 'CV',
  jd: 'Job description',
  extras: 'Extras',
};

/** The pitch score card: every number as the API sent it (the Core computed it); the UI never rounds or adjusts. */
export function PitchResult({ sessionId, view }: { sessionId: string; view: EvaluationView }) {
  const api = useApi();
  const navigate = useNavigate();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const names = new Map(view.criteria.map((c) => [c.id, c.name]));
  const fixes = view.evaluation.improvements.slice(0, 3);
  const inconsistencies = view.evaluation.inconsistencies;

  async function pause() {
    setBusy(true);
    setError(null);
    try {
      await api.pauseSession(sessionId);
      navigate('/');
    } catch (e) {
      setError(e);
      setBusy(false);
    }
  }

  return (
    <div className={styles.panel}>
      <h2 id="result-h">Pitch score</h2>
      <div className={`card ${styles.room}`} data-ui="room">
        <p className={styles.score}>
          <span data-testid="pitch-score">{view.score.total}</span>
          <span className={styles.scoreOf}>/100</span>
        </p>
        <p>{view.evaluation.summary}</p>

        <div className={styles.tableWrap}>
          <table className={styles.table}>
            <caption className="visually-hidden">Pitch criteria</caption>
            <thead>
              <tr>
                <th scope="col">Criterion</th>
                <th scope="col">Weight</th>
                <th scope="col">Score</th>
                <th scope="col">Points</th>
              </tr>
            </thead>
            <tbody>
              {view.score.criteria.map((c) => (
                <tr key={c.id}>
                  <th scope="row">{names.get(c.id) ?? c.id}</th>
                  <td>{c.weight}</td>
                  <td>{c.score}/10</td>
                  <td>{c.points}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>

        <h3>Top 3 fixes for the pitch</h3>
        <ol className={styles.findings}>
          {fixes.map((fix, i) => (
            <li key={i}>
              <p className={styles.findingTitle}>{fix.issue}</p>
              {fix.evidence[0] ? <blockquote className={styles.quote}>{fix.evidence[0].quote}</blockquote> : null}
              <p>{fix.fix}</p>
            </li>
          ))}
        </ol>

        {inconsistencies.length > 0 ? (
          <>
            <h3>Possible inconsistencies with the CV</h3>
            <ul className={styles.findings}>
              {inconsistencies.map((item, i) => (
                <li key={i}>
                  <p className={styles.findingTitle}>Possibly inconsistent: {item.claim}</p>
                  {item.evidence.map((e, j) => (
                    <div key={j}>
                      <p className="meta">{sourceNames[e.source]}</p>
                      <blockquote className={styles.quote}>{e.quote}</blockquote>
                    </div>
                  ))}
                  <p>A question that would clear it up: {item.clarifyingQuestion}</p>
                </li>
              ))}
            </ul>
          </>
        ) : null}

        <div className="btn-row">
          <button
            type="button"
            className="btn btn--primary"
            onClick={() => navigate(`/sessions/${encodeURIComponent(sessionId)}/interview`)}
          >
            Continue to the interview
          </button>
          <button type="button" className="btn btn--secondary" onClick={() => void pause()} disabled={busy}>
            Pause the attempt
          </button>
        </div>
        {error ? <ErrorNotice error={error} title="The attempt was not paused" /> : null}
      </div>
    </div>
  );
}
