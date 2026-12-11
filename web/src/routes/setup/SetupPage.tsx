import { useCallback } from 'react';
import { Link } from 'react-router-dom';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { AppConfig, CvView } from '../../api/types';
import { useResource } from '../../api/useResource';
import { ErrorNotice } from '../../components/ErrorNotice';
import { Section } from '../../components/Section';
import { CvSection } from './CvSection';
import { SettingsForm } from './SettingsForm';
import { VoiceCard } from './VoiceCard';
import { WorkspaceChecks } from './WorkspaceChecks';
import styles from './Setup.module.css';

export function SetupPage() {
  const api = useApi();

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

  return (
    <>
      <Section labelledBy="setup-h" head>
        <h1 id="setup-h">Interview practice setup</h1>
        <p className="lead">
          Check the workspace, import your CV and set the interview budget. Everything is saved in <code>me/</code> on this
          computer.
        </p>
        <div className="btn-row">
          <a className="btn btn--secondary" href="#cv-h">
            Import a CV
          </a>
        </div>
      </Section>

      {loading ? (
        <Section labelledBy="steps-h">
          <h2 id="steps-h">Setup steps</h2>
          <p role="status">Running the workspace checks…</p>
        </Section>
      ) : (
        <Section labelledBy="steps-h">
          <h2 id="steps-h">Setup steps</h2>

          <div className={styles.step}>
            <h3 id="checks-h">1. Workspace checks</h3>
            {doctor.state.status === 'error' ? <ErrorNotice error={doctor.state.error} /> : null}
            {doctor.state.status === 'ready' ? (
              <WorkspaceChecks items={doctor.state.value} onWorkspaceCreated={onWorkspaceCreated} />
            ) : null}
          </div>

          <div className={styles.step}>
            <h3 id="cv-h">2. CV for the interview</h3>
            {cv.state.status === 'error' ? <ErrorNotice error={cv.state.error} /> : null}
            {cv.state.status === 'ready' ? <CvSection cv={cv.state.value} onImported={onCvImported} /> : null}
          </div>

          <div className={styles.step}>
            <h3 id="settings-h">3. Interview settings</h3>
            {config.state.status === 'error' ? <ErrorNotice error={config.state.error} /> : null}
            {config.state.status === 'ready' && config.state.value === null ? (
              <p className="notice">Create the workspace first: the settings live in its config.json.</p>
            ) : null}
            {config.state.status === 'ready' && config.state.value !== null ? (
              <div className={styles.split}>
                <SettingsForm config={config.state.value} onSaved={setConfig} />
                <VoiceCard config={config.state.value} onSaved={setConfig} />
              </div>
            ) : null}
          </div>

          <div className={styles.next}>
            <p>With every check ready, the attempt starts with the pitch.</p>
            <div className="btn-row">
              <Link to="/" className="btn btn--primary">
                Start an attempt
              </Link>
            </div>
          </div>
        </Section>
      )}
    </>
  );
}
