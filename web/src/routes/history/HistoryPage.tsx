import { useCallback } from 'react';
import { Link } from 'react-router-dom';
import { useApi } from '../../api/ApiContext';
import type { HistoryResponse, HistoryRow } from '../../api/types';
import { useResource } from '../../api/useResource';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Block, Table } from '../../components/Table';
import { formatDate } from '../../format';
import { TrendChart } from './TrendChart';
import styles from './History.module.css';

export function HistoryPage() {
  const api = useApi();
  const fetchHistory = useCallback(() => api.history(), [api]);
  const { state } = useResource(fetchHistory);

  return (
    <Table
      turn="report"
      theirs={
        <>
          <h1 id="history-h">Interview practice history</h1>
          <p className="lead">Every attempt, oldest first, with the scores as they were recorded.</p>
        </>
      }
    >
      {state.status === 'loading' ? <p role="status">Loading the history…</p> : null}
      {state.status === 'error' ? <ErrorNotice error={state.error} title="The history could not be read" /> : null}
      {state.status === 'ready' ? <HistoryContent history={state.value} /> : null}
    </Table>
  );
}

function HistoryContent({ history }: { history: HistoryResponse }) {
  if (history.entries.length === 0) {
    return (
      <Block id="empty-h" title="No interview attempts yet" lead="Finish one and its three scores start the line here.">
        <div className="btn-row">
          <Link to="/" className="btn btn--primary">
            Start an attempt
          </Link>
        </div>
      </Block>
    );
  }

  return (
    <>
      <Block id="trend-h" title="Overall score by attempt">
        <TrendChart points={history.trends.overall} entries={history.entries} />
      </Block>

      <Block id="table-h" title="Scores of each attempt">
        <div className={styles.tableBox}>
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
        <div className="btn-row">
          <Link to="/" className="btn btn--primary">
            Start an attempt
          </Link>
        </div>
      </Block>
    </>
  );
}

function AttemptRow({ entry }: { entry: HistoryRow }) {
  const name = entry.label ?? entry.id;
  return (
    <tr>
      <td data-label="Date" className={styles.date}>{formatDate(entry.createdAt)}</td>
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
