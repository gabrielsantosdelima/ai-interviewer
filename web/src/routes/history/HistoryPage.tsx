import { useCallback } from 'react';
import { Link } from 'react-router-dom';
import { useApi } from '../../api/ApiContext';
import type { HistoryResponse, HistoryRow } from '../../api/types';
import { useResource } from '../../api/useResource';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Section } from '../../components/Section';
import { formatDate } from '../../format';
import { TrendChart } from './TrendChart';
import styles from './History.module.css';

export function HistoryPage() {
  const api = useApi();
  const fetchHistory = useCallback(() => api.history(), [api]);
  const { state } = useResource(fetchHistory);

  return (
    <>
      <Section
        labelledBy="history-h"
        head
        visual={
          state.status === 'ready' && state.value.entries.length > 0 ? (
            <div className={styles.trendBlock}>
              <p className="card-title" id="trend-h">
                Overall score history
              </p>
              <div className="card" data-ui="trend">
                <TrendChart points={state.value.trends.overall} entries={state.value.entries} />
              </div>
            </div>
          ) : null
        }
      >
        <h1 id="history-h">Interview practice history</h1>
        <p className="lead">Scores of every interview attempt, oldest first, as the scoring engine recorded them.</p>
        <div className="btn-row">
          <Link to="/" className="btn btn--primary">
            Start an attempt
          </Link>
        </div>
        {state.status === 'loading' ? <p>Loading the history…</p> : null}
        {state.status === 'error' ? <ErrorNotice error={state.error} /> : null}
      </Section>
      {state.status === 'ready' ? <HistoryContent history={state.value} /> : null}
    </>
  );
}

function HistoryContent({ history }: { history: HistoryResponse }) {
  if (history.entries.length === 0) {
    return (
      <Section labelledBy="empty-h">
        <h2 id="empty-h">No interview attempts yet</h2>
        <div className={`card ${styles.empty}`}>
          <p>Each attempt is a pitch, a timed technical interview and feedback. Its scores appear here.</p>
          <div className="btn-row">
            <Link to="/" className="btn btn--primary">
              Start an attempt
            </Link>
          </div>
        </div>
      </Section>
    );
  }

  return (
    <Section labelledBy="attempts-h">
      <h2 id="attempts-h">Interview attempts</h2>

      <div className={styles.block}>
        <h3 id="table-h">Scores of each attempt</h3>
        <div className="card" data-ui="attempts">
          <table className={styles.table} aria-labelledby="table-h">
            <thead>
              <tr>
                <th scope="col">Date</th>
                <th scope="col">Attempt</th>
                <th scope="col">Overall</th>
                <th scope="col">Pitch</th>
                <th scope="col">Interview</th>
                <th scope="col">Questions</th>
                <th scope="col">Weakest criterion</th>
              </tr>
            </thead>
            <tbody>
              {history.entries.map((entry) => (
                <AttemptRow key={entry.id} entry={entry} />
              ))}
            </tbody>
          </table>
        </div>
        {history.unreadable.length > 0 ? (
          <p className="notice notice--bad">
            Some attempts could not be read and are left out: {history.unreadable.join(', ')}.
          </p>
        ) : null}
      </div>

      <div className={styles.next}>
        <p>Each new attempt adds a row and a point to the line.</p>
        <div className="btn-row">
          <Link to="/" className="btn btn--primary">
            Start an attempt
          </Link>
        </div>
      </div>
    </Section>
  );
}

function AttemptRow({ entry }: { entry: HistoryRow }) {
  const name = entry.label ?? entry.id;
  return (
    <tr>
      <td data-label="Date">{formatDate(entry.createdAt)}</td>
      <th scope="row" data-label="Attempt">
        <Link to={`/sessions/${encodeURIComponent(entry.id)}/feedback`} className="link link--block">
          {name}
        </Link>
      </th>
      <td data-label="Overall" data-testid={`overall-${entry.id}`}>
        <Score value={entry.combinedScore} delta={entry.overallDelta} />
      </td>
      <td data-label="Pitch" data-testid={`pitch-${entry.id}`}>
        <Score value={entry.pitchScore} delta={entry.pitchDelta} />
      </td>
      <td data-label="Interview" data-testid={`interview-${entry.id}`}>
        <Score value={entry.interviewScore} delta={entry.interviewDelta} />
      </td>
      <td data-label="Questions">
        <span>
          {entry.questionsAsked}
          <span className="muted"> (minimum {entry.minQuestions})</span>
        </span>
      </td>
      <td data-label="Weakest criterion">{entry.weakestCriterion ?? <span className="muted">none</span>}</td>
    </tr>
  );
}

/** A score and its change as the API sent them; only a sign is added to the change. */
export function Score({ value, delta }: { value: number | null; delta: number | null }) {
  if (value === null) {
    return <span className="muted">not scored</span>;
  }
  return (
    <span className={styles.score}>
      <span className={styles.value}>{value}</span>
      {delta !== null ? (
        <span className={styles.delta} aria-label={`change ${signed(delta)}`}>
          {signed(delta)}
        </span>
      ) : null}
    </span>
  );
}

export function signed(delta: number): string {
  if (delta > 0) return `+${delta}`;
  if (delta < 0) return `−${Math.abs(delta)}`;
  return '±0';
}
