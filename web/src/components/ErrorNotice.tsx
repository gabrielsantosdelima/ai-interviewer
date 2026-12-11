import { ApiError, errorText } from '../api/ApiError';

/** An API failure as a sentence, with the issues the server named (path and message, as sent). */
export function ErrorNotice({ error, title }: { error: unknown; title?: string }) {
  const issues = error instanceof ApiError ? error.issues : [];
  return (
    <div className="notice notice--bad" role="alert">
      {title ? <p className="field__label">{title}</p> : null}
      <p>{errorText(error)}</p>
      {issues.length > 0 ? (
        <ul>
          {issues.map((issue, i) => (
            <li key={i}>
              {issue.path ? <code>{issue.path}</code> : null}
              {issue.path ? ': ' : null}
              {issue.message}
            </li>
          ))}
        </ul>
      ) : null}
    </div>
  );
}
