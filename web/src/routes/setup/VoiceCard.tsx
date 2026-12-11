import { useState } from 'react';
import { useApi } from '../../api/ApiContext';
import type { AppConfig } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import { speechConsentNotice, supportsVoiceAnswers, voiceUnsupportedNote } from '../../voice/support';
import styles from './Setup.module.css';

/** Browser support for spoken answers and the speech-service consent, saved at once with PUT /config. */
export function VoiceCard({ config, onSaved }: { config: AppConfig; onSaved: (config: AppConfig) => void }) {
  const api = useApi();
  const [supported] = useState(() => supportsVoiceAnswers());
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [status, setStatus] = useState('');
  const consent = config.voice.cloudSpeechConsent;

  async function setConsent(value: boolean) {
    setBusy(true);
    setError(null);
    setStatus('');
    try {
      const saved = await api.putConfig({ ...config, voice: { ...config.voice, cloudSpeechConsent: value } });
      onSaved(saved);
      setStatus(value ? 'Consent saved.' : 'Consent revoked. Recording asks again before it starts.');
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  return (
    <div className={`card ${styles.voice}`} data-ui="voice">
      <p className="card-title">Voice answers</p>
      <p>
        <span className={`status ${supported ? 'status--ok' : 'status--bad'}`}>
          {supported ? 'Supported here' : 'Not supported here'}
        </span>
      </p>
      <p>
        {supported ? 'This browser can transcribe a spoken pitch. You can always type instead.' : voiceUnsupportedNote}
      </p>

      <div className={styles.consent}>
        <p className="field__label">Speech service consent</p>
        <p className="notice">{speechConsentNotice}</p>
        <p>
          {consent
            ? 'You allowed it. The pitch room records without asking again.'
            : 'Not given. The pitch room asks before the first recording.'}
        </p>
        <div className="btn-row">
          {consent ? (
            <button type="button" className="btn btn--secondary" onClick={() => setConsent(false)} disabled={busy}>
              Revoke consent
            </button>
          ) : (
            <button type="button" className="btn btn--secondary" onClick={() => setConsent(true)} disabled={busy}>
              Allow the speech service
            </button>
          )}
        </div>
        <p role="status" className={styles.formStatus}>
          {status}
        </p>
        {error ? <ErrorNotice error={error} title="Consent was not saved" /> : null}
      </div>
    </div>
  );
}
