import styles from './ScoreRuler.module.css';

/** A score on its 0 to 100 scale. The number is printed exactly as the API sent it; the ruler only places it. */
export function ScoreRuler({ value, testId, main = false }: { value: number | null; testId: string; main?: boolean }) {
  return (
    <div className={`${styles.score} ${main ? styles.main : ''}`}>
      <p className={styles.number}>
        <span data-testid={testId}>{value ?? '–'}</span>
        <span className={styles.of}>/100</span>
      </p>
      <div className={styles.ruler} aria-hidden="true">
        {value !== null ? (
          <div className={styles.slide} style={{ transform: `translateX(${value}%)` }}>
            <span className={styles.pin} />
          </div>
        ) : null}
      </div>
    </div>
  );
}
