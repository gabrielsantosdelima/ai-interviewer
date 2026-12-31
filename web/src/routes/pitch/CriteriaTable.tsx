import type { EvaluationView } from '../../api/types';
import styles from './Pitch.module.css';

/** The criteria of one phase, every number as the API sent it. The bar repeats the score out of 10. */
export function CriteriaTable({ view, caption }: { view: EvaluationView; caption: string }) {
  const names = new Map(view.criteria.map((c) => [c.id, c.name]));
  return (
    <table className={styles.table}>
      <caption className="visually-hidden">{caption}</caption>
      <thead>
        <tr>
          <th scope="col">Criterion</th>
          <th scope="col">Weight</th>
          <th scope="col">Score</th>
          <th scope="col">Points</th>
        </tr>
      </thead>
      <tbody>
        {view.score.criteria.map((c) => (
          <tr key={c.id}>
            <th scope="row">
              {names.get(c.id) ?? c.id}
              <span className={styles.bar} aria-hidden="true">
                <span style={{ transform: `scaleX(${c.score / 10})` }} />
              </span>
            </th>
            <td>{c.weight}</td>
            <td>{c.score}/10</td>
            <td>{c.points}</td>
          </tr>
        ))}
      </tbody>
    </table>
  );
}
