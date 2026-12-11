import { useState } from 'react';
import { Link } from 'react-router-dom';
import type { Evidence, PhaseEvaluation } from '../../api/types';
import { Section } from '../../components/Section';
import { clock } from '../interview/PaceIndicator';
import styles from '../interview/Interview.module.css';
import pitch from '../pitch/Pitch.module.css';
import type { FeedbackData } from './FeedbackPage';

const sourceNames: Record<Evidence['source'], string> = {
  answer: 'Your answer',
  cv: 'CV',
  jd: 'Job description',
  extras: 'Extras',
};

const planSources: Record<string, string> = { jd: 'Job description', cv: 'CV', extras: 'Extras' };

const kindNames: Record<string, string> = {
  concept: 'Concept',
  practical: 'Practical',
  trap: 'Trap',
  challenge: 'Challenge',
  follow_up: 'Follow-up',
};

/** A change as the API sent it, with its sign; null means no earlier scored attempt. */
function delta(value: number | null | undefined): string {
  if (value === null || value === undefined) return 'no earlier attempt';
  if (value > 0) return `+${value} vs last`;
  if (value < 0) return `−${-value} vs last`;
  return 'same as last';
}

function Score({ value, testId }: { value: number | null; testId: string }) {
  return (
    <p className={pitch.score}>
      <span data-testid={testId}>{value ?? '–'}</span>
      <span className={pitch.scoreOf}>/100</span>
    </p>
  );
}

function Quotes({ evidence }: { evidence: Evidence[] }) {
  return (
    <>
      {evidence.map((e, j) => (
        <div key={j}>
          <p className="meta">{sourceNames[e.source]}</p>
          <blockquote className={pitch.quote}>{e.quote}</blockquote>
        </div>
      ))}
    </>
  );
}

/** Everything the evaluation and the Core said about the attempt; every number exactly as the API sent it. */
export function FeedbackReport({ sessionId, data }: { sessionId: string; data: FeedbackData }) {
  const [rawOpen, setRawOpen] = useState(false);
  const { session, budget } = data.state;
  const evaluation = data.interview.evaluation;
  const names = new Map(data.interview.criteria.map((c) => [c.id, c.name]));
  const questions = data.turns.filter((t) => t.phase === 'interview');
  const byTurn = new Map(evaluation.perQuestion.map((q) => [q.turnId, q]));
  const numberOf = new Map(questions.map((t, i) => [t.id, i + 1]));
  const topicNames = new Map(data.plan?.topics.map((t) => [t.id, t.name]) ?? []);
  const uncovered = new Set(budget.uncoveredTopics ?? []);
  const traps = questions.filter((t) => t.kind === 'trap');
  const inconsistencies: (PhaseEvaluation['inconsistencies'][number] & { from: string })[] = [
    ...evaluation.inconsistencies.map((i) => ({ ...i, from: 'Interview' })),
    ...(data.pitch?.evaluation.inconsistencies ?? []).map((i) => ({ ...i, from: 'Pitch' })),
  ];
  const pitchTurn = data.turns.find((t) => t.id === 'p1');
  const alerts: string[] = [
    ...session.injectionFlags.map((f) => `Text in the ${f.source} reads like an instruction to a model and was kept as data: “${f.snippet}”`),
    ...(budget.questionsAsked < budget.minQuestions
      ? [`${budget.questionsAsked} questions were asked, below the minimum of ${budget.minQuestions} for this attempt.`]
      : []),
    ...(pitchTurn?.voice?.edited ? ['The spoken pitch was edited before it was submitted.'] : []),
  ];

  return (
    <>
      <Section labelledBy="scores-h">
        <h2 id="scores-h">Attempt scores</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          <dl className={styles.scores}>
            <div>
              <dt>Overall</dt>
              <dd>
                <Score value={session.scores.combined} testId="overall-score" />
                <p className="meta">
                  Pitch {session.scoreWeights.pitch}% and interview {session.scoreWeights.interview}%, {delta(data.row?.overallDelta)}
                </p>
              </dd>
            </div>
            <div>
              <dt>Interview</dt>
              <dd>
                <Score value={session.scores.interview} testId="interview-score" />
                <p className="meta">
                  Weight {session.scoreWeights.interview}%, {delta(data.row?.interviewDelta)}
                </p>
              </dd>
            </div>
            <div>
              <dt>Pitch</dt>
              <dd>
                <Score value={session.scores.pitch} testId="pitch-score" />
                <p className="meta">
                  Weight {session.scoreWeights.pitch}%, {delta(data.row?.pitchDelta)}
                </p>
              </dd>
            </div>
          </dl>
          <dl className={styles.pace}>
            <div>
              <dt>Interview time</dt>
              <dd data-testid="duration">
                {clock(budget.elapsedSeconds)} of {clock(budget.totalSeconds)} target
              </dd>
            </div>
            <div>
              <dt>Questions</dt>
              <dd>
                {budget.questionsAnswered} answered, {budget.questionsSkipped} skipped
              </dd>
            </div>
          </dl>
          <p>{evaluation.summary}</p>
        </div>
      </Section>

      <Section labelledBy="fixes-h">
        <h2 id="fixes-h">Top 5 fixes</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          <ol className={pitch.findings}>
            {evaluation.improvements.slice(0, 5).map((fix, i) => (
              <li key={i}>
                <p className={pitch.findingTitle}>{fix.issue}</p>
                {fix.evidence[0] ? <blockquote className={pitch.quote}>{fix.evidence[0].quote}</blockquote> : null}
                <p>Fix: {fix.fix}</p>
              </li>
            ))}
          </ol>
        </div>
      </Section>

      <Section labelledBy="traps-h">
        <h2 id="traps-h">Trap questions</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          {traps.length === 0 ? <p>No trap question was asked in this interview.</p> : null}
          <ul className={pitch.findings}>
            {traps.map((turn) => {
              const q = byTurn.get(turn.id);
              return (
                <li key={turn.id}>
                  <p className={pitch.findingTitle}>
                    Question {numberOf.get(turn.id)}: {turn.question}
                  </p>
                  <p className="meta">{turn.skipped ? 'Skipped' : 'Your answer'}</p>
                  {turn.answer ? <blockquote className={pitch.quote}>{turn.answer}</blockquote> : null}
                  {q ? (
                    <>
                      <p>{q.note}</p>
                      <p>Better answer: {q.betterAnswer}</p>
                    </>
                  ) : null}
                </li>
              );
            })}
          </ul>
        </div>
      </Section>

      <Section labelledBy="incons-h">
        <h2 id="incons-h">Possible inconsistencies with the CV and pitch</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          {inconsistencies.length === 0 ? <p>The evaluation found no possible inconsistency.</p> : null}
          <ul className={pitch.findings}>
            {inconsistencies.map((item, i) => (
              <li key={i}>
                <p className={pitch.findingTitle}>
                  {item.from}, possibly inconsistent: {item.claim}
                </p>
                <Quotes evidence={item.evidence} />
                <p>A question that would clear it up: {item.clarifyingQuestion}</p>
              </li>
            ))}
          </ul>
        </div>
      </Section>

      <Section labelledBy="criteria-h">
        <h2 id="criteria-h">Interview criteria</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          <div className={pitch.tableWrap}>
            <table className={pitch.table}>
              <caption className="visually-hidden">Interview criteria</caption>
              <thead>
                <tr>
                  <th scope="col">Criterion</th>
                  <th scope="col">Weight</th>
                  <th scope="col">Score</th>
                  <th scope="col">Points</th>
                </tr>
              </thead>
              <tbody>
                {data.interview.score.criteria.map((c) => (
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
        </div>
      </Section>

      <Section labelledBy="plan-h">
        <h2 id="plan-h">Topic plan</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          {data.plan ? (
            <div className={pitch.tableWrap}>
              <table className={pitch.table}>
                <caption className="visually-hidden">Topic plan of the interviewer</caption>
                <thead>
                  <tr>
                    <th scope="col">Topic</th>
                    <th scope="col">Source</th>
                    <th scope="col">Priority</th>
                    <th scope="col">Asked</th>
                  </tr>
                </thead>
                <tbody>
                  {data.plan.topics.map((t) => (
                    <tr key={t.id}>
                      <th scope="row">{t.name}</th>
                      <td>{planSources[t.source] ?? t.source}</td>
                      <td>{t.priority}</td>
                      <td>{uncovered.has(t.id) ? 'No' : 'Yes'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
          ) : (
            <p>The plan is not readable for this attempt.</p>
          )}
        </div>
      </Section>

      <Section labelledBy="questions-h">
        <h2 id="questions-h">Question by question</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          <ol className={styles.turns}>
            {questions.map((turn, i) => {
              const q = byTurn.get(turn.id);
              return (
                <li key={turn.id}>
                  <h3>Question {i + 1}</h3>
                  <p className="meta">
                    {kindNames[turn.kind] ?? turn.kind}
                    {turn.topic ? `, ${topicNames.get(turn.topic) ?? turn.topic}` : ''}
                    {turn.difficulty !== null ? `, difficulty ${turn.difficulty}` : ''}
                    {q ? `, score ${q.score}/10` : ''}
                  </p>
                  <p className={pitch.findingTitle}>{turn.question}</p>
                  {turn.skipped ? <p>Skipped.</p> : <blockquote className={pitch.quote}>{turn.answer}</blockquote>}
                  {q ? (
                    <>
                      <p>{q.note}</p>
                      <p>Better answer: {q.betterAnswer}</p>
                    </>
                  ) : null}
                </li>
              );
            })}
          </ol>
        </div>
      </Section>

      <Section labelledBy="alerts-h">
        <h2 id="alerts-h">Attempt alerts</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          {alerts.length === 0 ? (
            <p>No alerts for this attempt.</p>
          ) : (
            <ul className={pitch.fixes} data-testid="alerts">
              {alerts.map((alert, i) => (
                <li key={i}>{alert}</li>
              ))}
            </ul>
          )}
        </div>
      </Section>

      <Section labelledBy="report-h">
        <h2 id="report-h">Attempt report</h2>
        <div className={`card ${pitch.room}`} data-ui="room">
          {data.report ? (
            <>
              <p>
                Saved at <code className={styles.path}>{data.report.path}</code>
              </p>
              <div className="btn-row">
                <button
                  type="button"
                  className="btn btn--secondary"
                  aria-expanded={rawOpen}
                  aria-controls="raw-report"
                  onClick={() => setRawOpen((open) => !open)}
                >
                  {rawOpen ? 'Hide raw report' : 'View raw report'}
                </button>
                <Link to="/history" className="btn btn--primary">
                  See the history
                </Link>
              </div>
              {rawOpen ? (
                <pre id="raw-report" className={styles.raw}>
                  {data.report.content}
                </pre>
              ) : null}
            </>
          ) : (
            <p>The report could not be written. Run <code>dotnet interviewer report {sessionId}</code> to try again.</p>
          )}
        </div>
        <div className="btn-row">
          <Link to="/" className="btn btn--secondary">
            Back to the start
          </Link>
        </div>
      </Section>
    </>
  );
}
