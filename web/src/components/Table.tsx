import type { ReactNode } from 'react';
import styles from './Table.module.css';

/**
 * Whose turn it is. It sets how much of the width the interviewer's side takes (`--edge` in base.css):
 * `opening` the first screen, `theirs` the interviewer is thinking, `yours` you are answering, `speaking` you are being
 * recorded, `report` there is much to read on your side.
 */
export type Turn = 'opening' | 'theirs' | 'yours' | 'speaking' | 'report';

/** The two sides every screen is built from: what the interviewer says on the left, what you do on the right. */
export function Table({
  turn,
  theirs,
  foot,
  children,
}: {
  turn: Turn;
  theirs: ReactNode;
  /** Small print at the bottom of the interviewer's side: pace, an index, a way back. */
  foot?: ReactNode;
  children: ReactNode;
}) {
  return (
    <div className={styles.table} data-turn={turn}>
      <div className={styles.theirs}>
        <div className={styles.said}>{theirs}</div>
        {foot ? <div className={styles.foot}>{foot}</div> : null}
      </div>
      <div className={styles.yours}>{children}</div>
    </div>
  );
}

/** The head of a room: which part of which attempt this is. Small, because the question is the headline. */
export function RoomHead({ id, title, attempt }: { id: string; title: string; attempt: string }) {
  return (
    <div className={styles.roomHead}>
      <h1 id={id}>{title}</h1>
      <p>Attempt {attempt}</p>
    </div>
  );
}

/** One titled part of the candidate's side. */
export function Block({ id, title, lead, children }: { id: string; title: string; lead?: ReactNode; children: ReactNode }) {
  return (
    <section className={styles.block} aria-labelledby={id}>
      <h2 id={id}>{title}</h2>
      {lead ? <p className={styles.blockLead}>{lead}</p> : null}
      {children}
    </section>
  );
}
