import type { DoctorItem } from '../api/types';

/** 503 `judgment_unavailable`: the reason as the host sent it and the failing workspace checks with their fix. */
export function JudgmentUnavailable({ what, reason, fixes }: { what: string; reason: string; fixes: DoctorItem[] }) {
  return (
    <>
      <div className="notice notice--bad" role="alert">
        <p>The interviewer is not available, so {what}. Everything recorded so far is saved.</p>
        <p>{reason}</p>
      </div>
      {fixes.length > 0 ? (
        <ul aria-label="Fixes from the workspace checks">
          {fixes.map((item) => (
            <li key={item.id}>
              {item.message}
              {item.fix ? (
                <>
                  : <code>{item.fix}</code>
                </>
              ) : null}
            </li>
          ))}
        </ul>
      ) : null}
    </>
  );
}
