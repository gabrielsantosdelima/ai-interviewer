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
};

export function WorkspaceChecks({ items, onWorkspaceCreated }: { items: DoctorItem[]; onWorkspaceCreated: () => void }) {
  const api = useApi();
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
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
    <div className="card" data-ui="checks">
      <ul className={styles.checks} aria-label="Checks">
        {items.map((item) => (
          <li key={item.id} className={styles.check}>
            <p className={styles.checkHead}>
              <strong className={styles.checkName}>{checkNames[item.id] ?? item.id}</strong>{' '}
              <span className={`status ${item.ok ? 'status--ok' : 'status--bad'}`}>{item.ok ? 'Ready' : 'Needs a fix'}</span>
            </p>
            <div className={styles.checkBody}>
              <p className="meta">{item.message}</p>
              {!item.ok && item.fix ? (
                <p className={styles.fix}>
                  Fix: <code>{item.fix}</code>
                </p>
              ) : null}
            </div>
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
    </div>
  );
}
