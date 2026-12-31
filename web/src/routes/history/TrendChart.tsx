import type { HistoryRow, TrendPoint } from '../../api/types';
import { formatDate } from '../../format';
import styles from './History.module.css';

const height = 240;
const top = 32;
const bottom = 40;
const plot = height - top - bottom;
const sidePad = 10; // percent of the width kept clear on each side

/**
 * The overall score of each attempt as a line, scale 0 to 100. The values are the API's, printed as sent; the chart only
 * places them. Horizontal positions are percentages, so the SVG fills its card at every width without scaling text.
 */
export function TrendChart({ points, entries }: { points: TrendPoint[]; entries: HistoryRow[] }) {
  if (points.length === 0) {
    return <p>No attempt has an overall score yet.</p>;
  }

  const x = (i: number) => (points.length === 1 ? 50 : sidePad + (i * (100 - 2 * sidePad)) / (points.length - 1));
  const y = (value: number) => top + ((100 - value) / 100) * plot;
  const dateOf = (id: string) => {
    const entry = entries.find((e) => e.id === id);
    return entry ? formatDate(entry.createdAt) : id;
  };
  // The line is drawn attempt by attempt, in the order they happened; 900 ms however many there are.
  const segmentMs = Math.round(900 / Math.max(1, points.length - 1));
  const summary = points.map((p) => `${dateOf(p.id)}: ${p.value}`).join('; ');

  return (
    <svg className={styles.chart} height={height} role="img" aria-label={`Overall score by attempt, out of 100. ${summary}`}>
      {[0, 50, 100].map((tick) => (
        <g key={tick}>
          <line x1="0" x2="100%" y1={y(tick)} y2={y(tick)} className={styles.grid} />
          <text x="0" y={y(tick) - 6} className={styles.tick}>
            {tick}
          </text>
        </g>
      ))}
      {points.slice(1).map((p, i) => (
        <line
          key={p.id}
          x1={`${x(i)}%`}
          x2={`${x(i + 1)}%`}
          y1={y(points[i]?.value ?? 0)}
          y2={y(p.value)}
          pathLength="1"
          className={styles.trend}
          style={{ animationDelay: `${300 + i * segmentMs}ms`, animationDuration: `${segmentMs}ms` }}
        />
      ))}
      {points.map((p, i) => (
        <g key={p.id}>
          <circle cx={`${x(i)}%`} cy={y(p.value)} r="6" className={styles.dot} />
          <text x={`${x(i)}%`} y={y(p.value) - 12} textAnchor="middle" className={styles.pointValue}>
            {p.value}
          </text>
          <text x={`${x(i)}%`} y={height - 12} textAnchor="middle" className={styles.tick}>
            {i + 1}
          </text>
        </g>
      ))}
    </svg>
  );
}
