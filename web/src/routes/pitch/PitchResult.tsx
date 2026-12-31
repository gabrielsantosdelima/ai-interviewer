import { useState, type ReactNode } from 'react';
import { useNavigate } from 'react-router-dom';
import { useApi } from '../../api/ApiContext';
import type { Evidence, EvaluationView } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { ScoreRuler } from '../../components/ScoreRuler';
import { Block, Table } from '../../components/Table';
import { Quote } from '../../components/Voice';
import { CriteriaTable } from './CriteriaTable';
import styles from './Pitch.module.css';

const sourceNames: Record<Evidence['source'], string> = {
  answer: 'Your answer',
  cv: 'CV',
  jd: 'Job description',
  extras: 'Extras',
};

/** The pitch score card: every number as the API sent it (the Core computed it); the UI never rounds or adjusts. */
export function PitchResult({ head, sessionId, view }: { head: ReactNode; sessionId: string; view: EvaluationView }) {
  const api = useApi();
  const navigate = useNavigate();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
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
    <Table
      turn="yours"
      theirs={
        <>
          {head}
          <h2 id="result-h">Pitch score</h2>
          <p className="lead">{view.evaluation.summary}</p>
        </>
      }
    >
      <ScoreRuler value={view.score.total} testId="pitch-score" main />
      <div className="btn-row">
        <button
          type="button"
          className="btn btn--primary"
          onClick={() => navigate(`/sessions/${encodeURIComponent(sessionId)}/interview`)}
        >
          Continue to the interview
        </button>
        <button type="button" className="btn" onClick={() => void pause()} disabled={busy}>
          Pause the attempt
        </button>
      </div>
      {error ? <ErrorNotice error={error} title="The attempt was not paused" /> : null}

      <Block id="pitch-fixes-h" title="Top 3 fixes for the pitch">
        <ol className={styles.findings}>
          {fixes.map((fix, i) => (
            <li key={i}>
              <h3>{fix.issue}</h3>
              {fix.evidence[0] ? <Quote>{fix.evidence[0].quote}</Quote> : null}
              <p>{fix.fix}</p>
            </li>
          ))}
        </ol>
      </Block>

      {inconsistencies.length > 0 ? (
        <Block id="pitch-incons-h" title="Possible inconsistencies with the CV">
          <ul className={styles.findings}>
            {inconsistencies.map((item, i) => (
              <li key={i}>
                <h3>Possibly inconsistent: {item.claim}</h3>
                {item.evidence.map((e, j) => (
                  <Quote key={j} source={sourceNames[e.source]}>
                    {e.quote}
                  </Quote>
                ))}
                <p>A question that would clear it up: {item.clarifyingQuestion}</p>
              </li>
            ))}
          </ul>
        </Block>
      ) : null}

      <Block id="pitch-criteria-h" title="Score by criterion">
        <CriteriaTable view={view} caption="Pitch criteria" />
      </Block>
    </Table>
  );
}
