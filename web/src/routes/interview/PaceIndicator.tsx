import type { BudgetPace, BudgetView } from '../../api/types';
import styles from './Interview.module.css';

const paceNames: Record<BudgetPace, string> = {
  ok: 'On pace',
  speed_up: 'Speed up',
  over_time: 'Over time',
};

/** m:ss of a number of seconds (a clock format; the seconds are the Core's). */
export function clock(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
}

/**
 * The pace of the interview, from the Core's budget: questions asked against the min–max range, time against the
 * target, and the pace word. Deliberately nothing else: no score, no plan, no topic, no kind, no difficulty.
 */
export function PaceIndicator({ budget }: { budget: BudgetView }) {
  const share = (value: number, of: number) => `scaleX(${of > 0 ? Math.min(1, value / of) : 0})`;
  return (
    <dl className={styles.pace} aria-label="Interview pace" data-testid="pace">
      <div>
        <dt>Questions asked</dt>
        <dd>
          {budget.questionsAsked} of {budget.minQuestions}–{budget.maxQuestions}
        </dd>
        <dd className={styles.track} aria-hidden="true">
          <span style={{ transform: share(budget.questionsAsked, budget.maxQuestions) }} />
        </dd>
      </div>
      <div>
        <dt>Time</dt>
        <dd>
          {clock(budget.elapsedSeconds)} of {clock(budget.totalSeconds)}
        </dd>
        <dd className={styles.track} aria-hidden="true">
          <span style={{ transform: share(budget.elapsedSeconds, budget.totalSeconds) }} />
        </dd>
      </div>
      <div>
        <dt>Pace</dt>
        <dd>{paceNames[budget.pace]}</dd>
      </div>
    </dl>
  );
}
