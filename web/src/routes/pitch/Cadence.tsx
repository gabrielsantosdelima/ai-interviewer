import styles from './Pitch.module.css';

/** Words the browser recognized at one moment of the recording. */
export interface Beat {
  at: number;
  words: number;
}

/**
 * The rhythm of the pitch along its five minutes: a stroke where words landed, taller when more came at once, and a gap
 * where there was silence. It is drawn from the recognized words, not from the sound level, which the browser does not give.
 */
export function Cadence({ beats, elapsed, limit }: { beats: Beat[]; elapsed: number; limit: number }) {
  return (
    <div className={styles.cadence} aria-hidden="true">
      <div className={styles.head} style={{ transform: `translateX(${(elapsed / limit) * 100}%)` }} />
      {beats.map((beat, i) => (
        <span
          key={i}
          className={styles.beat}
          style={{ left: `${(beat.at / limit) * 100}%`, height: `${Math.min(100, 25 + beat.words * 15)}%` }}
        />
      ))}
    </div>
  );
}
