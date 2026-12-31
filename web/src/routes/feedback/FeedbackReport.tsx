import { useState, type ReactNode } from 'react';
import { Link } from 'react-router-dom';
import type { Evidence, PhaseEvaluation } from '../../api/types';
import { ScoreRuler } from '../../components/ScoreRuler';
import { Block, Table } from '../../components/Table';
import { Quote } from '../../components/Voice';
import { clock } from '../interview/PaceIndicator';
import styles from '../interview/Interview.module.css';
import { CriteriaTable } from '../pitch/CriteriaTable';
import pitch from '../pitch/Pitch.module.css';
import type { FeedbackData } from './FeedbackPage';
import { useCurrentSection } from './useCurrentSection';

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

const sections: [id: string, title: string][] = [
  ['scores-h', 'Attempt scores'],
  ['fixes-h', 'Top 5 fixes'],
  ['traps-h', 'Trap questions'],
  ['incons-h', 'Possible inconsistencies with the CV and pitch'],
  ['criteria-h', 'Interview criteria'],
  ['plan-h', 'Topic plan'],
  ['questions-h', 'Question by question'],
  ['alerts-h', 'Attempt alerts'],
  ['report-h', 'Attempt report'],
];
const sectionIds = sections.map(([id]) => id);
const titleOf = Object.fromEntries(sections);

/** Everything the evaluation and the Core said about the attempt; every number exactly as the API sent it. */
export function FeedbackReport({ head, sessionId, data }: { head: ReactNode; sessionId: string; data: FeedbackData }) {
  const [rawOpen, setRawOpen] = useState(false);
  const currentSection = useCurrentSection(sectionIds);
  const { session, budget } = data.state;
  const evaluation = data.interview.evaluation;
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
    <Table
      turn="report"
      theirs={
        <>
          {head}
          <p className="lead">{evaluation.summary}</p>
        </>
      }
      foot={
        <nav aria-label="Feedback sections">
          <ul className={styles.index}>
            {sections.map(([id, title]) => (
              <li key={id}>
                <a href={`#${id}`} aria-current={currentSection === id ? 'true' : undefined}>
                  {title}
                </a>
              </li>
            ))}
          </ul>
        </nav>
      }
    >
      <Block id="scores-h" title={titleOf['scores-h']!}>
          <dl className={styles.scores}>
            <div>
              <dt>Overall</dt>
              <dd>
                <ScoreRuler value={session.scores.combined} testId="overall-score" main />
                <p className="meta">
                  Pitch {session.scoreWeights.pitch}% and interview {session.scoreWeights.interview}%, {delta(data.row?.overallDelta)}
                </p>
              </dd>
            </div>
            <div>
              <dt>Interview</dt>
              <dd>
                <ScoreRuler value={session.scores.interview} testId="interview-score" />
                <p className="meta">
                  Weight {session.scoreWeights.interview}%, {delta(data.row?.interviewDelta)}
                </p>
              </dd>
            </div>
            <div>
              <dt>Pitch</dt>
              <dd>
                <ScoreRuler value={session.scores.pitch} testId="pitch-score" />
                <p className="meta">
                  Weight {session.scoreWeights.pitch}%, {delta(data.row?.pitchDelta)}
                </p>
              </dd>
            </div>
          </dl>
          <dl className={styles.totals}>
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
      </Block>

      <Block id="fixes-h" title={titleOf['fixes-h']!}>
          <ol className={pitch.findings}>
            {evaluation.improvements.slice(0, 5).map((fix, i) => (
              <li key={i}>
                <h3>{fix.issue}</h3>
                {fix.evidence[0] ? <Quote>{fix.evidence[0].quote}</Quote> : null}
                <p>Fix: {fix.fix}</p>
              </li>
            ))}
          </ol>
      </Block>

      <Block id="traps-h" title={titleOf['traps-h']!}>
          {traps.length === 0 ? <p>No trap question was asked in this interview.</p> : null}
          <ul className={pitch.findings}>
            {traps.map((turn) => {
              const q = byTurn.get(turn.id);
              return (
                <li key={turn.id}>
                  <h3>
                    Question {numberOf.get(turn.id)}: {turn.question}
                  </h3>
                  <p className="meta">{turn.skipped ? 'Skipped' : 'Your answer'}</p>
                  {turn.answer ? <Quote>{turn.answer}</Quote> : null}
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
      </Block>

      <Block id="incons-h" title={titleOf['incons-h']!}>
          {inconsistencies.length === 0 ? <p>The evaluation found no possible inconsistency.</p> : null}
          <ul className={pitch.findings}>
            {inconsistencies.map((item, i) => (
              <li key={i}>
                <h3>
                  {item.from}, possibly inconsistent: {item.claim}
                </h3>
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

      <Block id="criteria-h" title={titleOf['criteria-h']!}>
        <CriteriaTable view={data.interview} caption="Interview criteria" />
      </Block>

      <Block id="plan-h" title={titleOf['plan-h']!}>
          {data.plan ? (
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
          ) : (
            <p>The plan is not readable for this attempt.</p>
          )}
      </Block>

      <Block id="questions-h" title={titleOf['questions-h']!}>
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
                  <p className={styles.asked}>{turn.question}</p>
                  {turn.skipped ? <p>Skipped.</p> : <blockquote className={styles.answer}>{turn.answer}</blockquote>}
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
      </Block>

      <Block id="alerts-h" title={titleOf['alerts-h']!}>
          {alerts.length === 0 ? (
            <p>No alerts for this attempt.</p>
          ) : (
            <ul className={pitch.fixes} data-testid="alerts">
              {alerts.map((alert, i) => (
                <li key={i}>{alert}</li>
              ))}
            </ul>
          )}
      </Block>

      <Block id="report-h" title={titleOf['report-h']!}>
          {data.report ? (
            <>
              <p>
                Saved at <code>{data.report.path}</code>
              </p>
              <div className="btn-row">
                <button
                  type="button"
                  className="btn"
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
      </Block>
    </Table>
  );
}
