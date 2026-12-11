import { useEffect, useRef, useState, type ReactNode } from 'react';
import { useApi } from '../../api/ApiContext';
import type { AnswerResult, BudgetView, Turn } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { clearDraft, loadDraft, saveDraft } from '../../voice/draft';
import pitch from '../pitch/Pitch.module.css';
import { isStale } from '../pitch/PitchPage';
import styles from './Interview.module.css';
import { PaceIndicator } from './PaceIndicator';

/**
 * One open question: "Question N", the exact recorded text, the answer box and the three actions. The turn's topic,
 * kind and difficulty are never read here. The typed text is kept per turn in sessionStorage until the Core records it.
 */
export function QuestionPanel({
  sessionId,
  turn,
  number,
  budget,
  opening,
  focus,
  notes,
  onClosed,
  onEnd,
  onStale,
}: {
  sessionId: string;
  turn: Turn;
  number: number;
  budget: BudgetView | null;
  /** The opening line's question count, shown above the first question after the plan. */
  opening: number | null;
  /** Moves focus to the heading: true when the question arrived while the room was open, false on a page load. */
  focus: boolean;
  /** The Core's notes on the saved texts, shown under the first question's heading. */
  notes?: ReactNode;
  onClosed: (result: AnswerResult) => void;
  onEnd: () => void;
  onStale: () => void;
}) {
  const api = useApi();
  const [text, setText] = useState(() => loadDraft(sessionId, turn.id)?.text ?? '');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [confirming, setConfirming] = useState(false);
  const heading = useRef<HTMLHeadingElement>(null);

  useEffect(() => {
    if (focus) heading.current?.focus();
  }, [turn.id, focus]);

  function change(value: string) {
    setText(value);
    saveDraft(sessionId, turn.id, { mode: 'typed', text: value });
  }

  async function close(action: () => Promise<AnswerResult>) {
    setBusy(true);
    setError(null);
    try {
      const result = await action();
      clearDraft(sessionId, turn.id);
      onClosed(result);
    } catch (e) {
      setBusy(false);
      if (isStale(e)) {
        onStale();
        return;
      }
      setError(e);
    }
  }

  return (
    <div className={pitch.panel}>
      <h2 id="step-h" ref={heading} tabIndex={-1} className={styles.questionHead}>
        Question {number}
      </h2>
      {opening !== null && number === 1 ? (
        <p className="notice">
          The interview has about {opening} questions. Answer each one in your own words; the scores come after the last one.
        </p>
      ) : null}
      {notes}
      <div className={`card ${pitch.room}`} data-ui="room">
        {budget ? <PaceIndicator budget={budget} /> : null}
        <p className={pitch.question} data-testid="question">
          {turn.question}
        </p>
        <div className="field">
          <label className="field__label" htmlFor="answer-text">
            Your answer
          </label>
          <textarea
            id="answer-text"
            className="textarea"
            value={text}
            onChange={(e) => change(e.target.value)}
            aria-describedby="answer-hint"
          />
          <p className="field__hint" id="answer-hint">
            Recorded exactly as typed
          </p>
        </div>
        <div className="btn-row">
          <button type="button" className="btn btn--primary" onClick={() => void close(() => api.answerTurn(sessionId, turn.id, { text }))} disabled={busy}>
            Submit answer
          </button>
          <button type="button" className="btn btn--secondary" onClick={() => void close(() => api.skipTurn(sessionId, turn.id))} disabled={busy}>
            Skip question
          </button>
          <button type="button" className="btn btn--secondary" onClick={() => setConfirming(true)} disabled={busy || confirming}>
            End interview
          </button>
        </div>
        {confirming ? (
          <div className="notice" role="alertdialog" aria-labelledby="end-h" aria-describedby="end-d">
            <p className="field__label" id="end-h">
              End the interview now?
            </p>
            <p id="end-d">This question is skipped and the evaluation starts. The interview cannot be continued.</p>
            <div className="btn-row">
              <button type="button" className="btn btn--primary" onClick={onEnd}>
                Confirm end interview
              </button>
              <button type="button" className="btn btn--secondary" onClick={() => setConfirming(false)}>
                Keep answering
              </button>
            </div>
          </div>
        ) : null}
        {error ? <ErrorNotice error={error} title="The answer was not recorded" /> : null}
      </div>
    </div>
  );
}
