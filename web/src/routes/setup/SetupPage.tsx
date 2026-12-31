import { useCallback } from 'react';
import { Link, useLocation } from 'react-router-dom';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { AppConfig, CvView } from '../../api/types';
import { useResource } from '../../api/useResource';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Block, Table } from '../../components/Table';
import { CvSection } from './CvSection';
import { SettingsForm } from './SettingsForm';
import { VoiceCard } from './VoiceCard';
import { WorkspaceChecks } from './WorkspaceChecks';
import styles from './Setup.module.css';

export function SetupPage() {
  const api = useApi();
  // Set by the attempt screen when it sent the reader here: say why.
  const blocked = (useLocation().state as { blocked?: boolean } | null)?.blocked === true;

  const fetchDoctor = useCallback(() => api.doctor(), [api]);
  // No config yet (workspace not initialized) is a state of the screen, not a failure.
  const fetchConfig = useCallback(
    () =>
      api.getConfig().catch((error: unknown) => {
        if (error instanceof ApiError && error.status === 404) return null;
        throw error;
      }),
    [api],
  );
  const fetchCv = useCallback(() => api.getCv(), [api]);

  const doctor = useResource(fetchDoctor);
  const config = useResource<AppConfig | null>(fetchConfig);
  const cv = useResource(fetchCv);

  const reloadDoctor = doctor.reload;
  const reloadConfig = config.reload;
  const reloadCv = cv.reload;
  const setCv = cv.set;
  const setConfig = config.set;

  const onWorkspaceCreated = useCallback(() => {
    reloadDoctor();
    reloadConfig();
    reloadCv();
  }, [reloadDoctor, reloadConfig, reloadCv]);

  const onCvImported = useCallback(
    (value: CvView) => {
      setCv(value);
      reloadDoctor();
    },
    [setCv, reloadDoctor],
  );

  // Everything appears at once, so nothing already on screen moves when the data arrives.
  const loading = [doctor.state, config.state, cv.state].some((r) => r.status === 'loading');

  const failing = doctor.state.status === 'ready' ? doctor.state.value.filter((item) => !item.ok).length : 0;
  const ready = !loading && doctor.state.status === 'ready' && failing === 0;
  const toFix = failing === 1 ? 'One check needs a fix' : `${failing} checks need a fix`;

  return (
    <Table
      turn="report"
      theirs={
        <>
          <h1 id="setup-h">Interview practice setup</h1>
          <p className="lead">
            {failing > 0 ? `${toFix} before an attempt can start. ` : null}
            Everything stays in <code>me/</code> on this computer.
          </p>
          {ready ? (
            <Link to="/" className={`btn ${styles.go}`}>
              Go to the attempt
            </Link>
          ) : null}
        </>
      }
      foot={
        loading ? null : (
          <nav aria-label="Setup steps">
            <ol className={styles.index}>
              <li>
                <a className="link" href="#checks-h">
                  Workspace checks
                </a>
                {doctor.state.status === 'ready' ? (failing === 0 ? ', all ready' : `, ${failing} to fix`) : null}
              </li>
              <li>
                <a className="link" href="#cv-h">
                  CV for the interview
                </a>
                {cv.state.status === 'ready' ? (cv.state.value ? ', imported' : ', missing') : null}
              </li>
              <li>
                <a className="link" href="#settings-h">
                  Interview settings
                </a>
              </li>
            </ol>
          </nav>
        )
      }
    >
      {loading ? (
        <p role="status">Running the workspace checks…</p>
      ) : (
        <>
          {blocked && failing > 0 ? (
            <p className="notice" role="status">
              You are here because an attempt needs every check ready: without them the pitch could not be scored.
            </p>
          ) : null}
          <Block id="checks-h" title="Workspace checks">
            {doctor.state.status === 'error' ? <ErrorNotice error={doctor.state.error} /> : null}
            {doctor.state.status === 'ready' ? (
              <WorkspaceChecks items={doctor.state.value} onWorkspaceCreated={onWorkspaceCreated} onRecheck={reloadDoctor} />
            ) : null}
          </Block>

          <Block id="cv-h" title="CV for the interview">
            {cv.state.status === 'error' ? <ErrorNotice error={cv.state.error} /> : null}
            {cv.state.status === 'ready' ? <CvSection cv={cv.state.value} onImported={onCvImported} /> : null}
          </Block>

          <Block id="settings-h" title="Interview settings">
            {config.state.status === 'error' ? <ErrorNotice error={config.state.error} /> : null}
            {config.state.status === 'ready' && config.state.value === null ? (
              <p className="notice">Create the workspace first: the settings live in its config.json.</p>
            ) : null}
            {config.state.status === 'ready' && config.state.value !== null ? (
              <>
                <SettingsForm config={config.state.value} onSaved={setConfig} />
                <VoiceCard config={config.state.value} onSaved={setConfig} />
              </>
            ) : null}
          </Block>

          <div className={styles.next}>
            {ready ? (
              <>
                <p>Everything is ready. The attempt starts with the pitch.</p>
                <Link to="/" className="btn btn--primary">
                  Go to the attempt
                </Link>
              </>
            ) : (
              <>
                <p>{failing > 0 ? `${toFix} before an attempt can start.` : 'The checks could not run.'}</p>
                <a href="#checks-h" className="btn">
                  Back to the checks
                </a>
              </>
            )}
          </div>
        </>
      )}
    </Table>
  );
}
