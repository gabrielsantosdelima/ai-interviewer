import { useState } from 'react';
import { useApi } from '../../api/ApiContext';
import type { DoctorItem } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import styles from './Setup.module.css';

const checkNames: Record<string, string> = {
  dotnet: '.NET runtime',
  workspace: 'Workspace',
  config: 'Settings file',
  cv: 'CV',
  rubric: 'Scoring rubric',
  sessions: 'Attempts',
  'judgment-workspace': 'Interview folder',
  'judgment-claude': 'Claude Code',
  'judgment-tool': 'Command-line tool',
};

export function WorkspaceChecks({
  items,
  onWorkspaceCreated,
  onRecheck,
}: {
  items: DoctorItem[];
  onWorkspaceCreated: () => void;
  onRecheck: () => void;
}) {
  const api = useApi();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  // The list being checked again; a new list, same or not, means the run ended.
  const [rechecked, setRechecked] = useState<DoctorItem[] | null>(null);
  const rechecking = rechecked === items;
  const failing = items.some((item) => !item.ok);
  const workspaceMissing = items.some((item) => item.id === 'workspace' && !item.ok);

  async function createWorkspace() {
    setBusy(true);
    setError(null);
    try {
      await api.initWorkspace();
      onWorkspaceCreated();
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className={styles.stack}>
      <ul className={styles.checks} aria-label="Checks">
        {items.map((item) => (
          <li key={item.id} className={styles.check}>
            <strong className={styles.checkName}>{checkNames[item.id] ?? item.id}</strong>
            <div className={styles.checkBody}>
              <p className="meta">{item.message}</p>
              {!item.ok && item.fix ? (
                <p className={styles.fix}>
                  Fix: <code>{item.fix}</code>
                </p>
              ) : null}
            </div>
            <span className={`status ${item.ok ? 'status--ok' : 'status--bad'}`}>{item.ok ? 'Ready' : 'Needs a fix'}</span>
          </li>
        ))}
      </ul>
      {workspaceMissing ? (
        <div className={styles.actions}>
          <button type="button" className="btn btn--primary" onClick={createWorkspace} disabled={busy}>
            Create the workspace
          </button>
          {error ? <ErrorNotice error={error} /> : null}
        </div>
      ) : null}
      {failing && !workspaceMissing ? (
        <div className="btn-row">
          <button
            type="button"
            className="btn"
            disabled={rechecking}
            onClick={() => {
              setRechecked(items);
              onRecheck();
            }}
          >
            {rechecking ? 'Checking…' : 'Check again'}
          </button>
        </div>
      ) : null}
    </div>
  );
}
