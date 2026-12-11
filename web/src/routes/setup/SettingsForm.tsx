import { useRef, useState, type FormEvent } from 'react';
import { ApiError } from '../../api/ApiError';
import { useApi } from '../../api/ApiContext';
import type { AppConfig, ProblemIssue } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import styles from './Setup.module.css';

type FieldKey = 'language' | 'totalMinutes' | 'questions' | 'weights' | 'voice';

/** Which on-screen field shows an issue, by the path the server sent. Unknown paths go to the form-level list. */
export function fieldForPath(path: string): FieldKey | null {
  if (path === 'language') return 'language';
  if (path === 'budget.totalMinutes') return 'totalMinutes';
  if (path === 'budget' || path === 'budget.minQuestions' || path === 'budget.maxQuestions') return 'questions';
  if (path === 'scoreWeights' || path.startsWith('scoreWeights.')) return 'weights';
  if (path === 'voice' || path === 'voice.enabled' || path === 'voice.speakQuestions') return 'voice';
  return null;
}

const firstInputOf: Record<FieldKey, string> = {
  language: 'language',
  totalMinutes: 'total-minutes',
  questions: 'min-questions',
  weights: 'pitch-weight',
  voice: 'voice-enabled',
};

interface Draft {
  language: string;
  totalMinutes: string;
  minQuestions: string;
  maxQuestions: string;
  pitchWeight: string;
  interviewWeight: string;
  voiceEnabled: boolean;
  speakQuestions: boolean;
}

function draftOf(config: AppConfig): Draft {
  return {
    language: config.language,
    totalMinutes: String(config.budget.totalMinutes),
    minQuestions: String(config.budget.minQuestions),
    maxQuestions: String(config.budget.maxQuestions),
    pitchWeight: String(config.scoreWeights.pitch),
    interviewWeight: String(config.scoreWeights.interview),
    voiceEnabled: config.voice.enabled,
    speakQuestions: config.voice.speakQuestions,
  };
}

const wholeNumber = /^\d+$/;

export function SettingsForm({ config, onSaved }: { config: AppConfig; onSaved: (config: AppConfig) => void }) {
  const api = useApi();
  const form = useRef<HTMLFormElement>(null);
  const [draft, setDraft] = useState<Draft>(() => draftOf(config));
  const [fieldErrors, setFieldErrors] = useState<Partial<Record<FieldKey, string[]>>>({});
  const [otherIssues, setOtherIssues] = useState<ProblemIssue[]>([]);
  const [failure, setFailure] = useState<unknown>(null);
  const [status, setStatus] = useState('');
  const [busy, setBusy] = useState(false);

  function set<K extends keyof Draft>(key: K, value: Draft[K]) {
    setDraft((d) => ({ ...d, [key]: value }));
  }

  function showErrors(errors: Partial<Record<FieldKey, string[]>>, other: ProblemIssue[]) {
    setFieldErrors(errors);
    setOtherIssues(other);
    const keys = Object.keys(errors) as FieldKey[];
    const count = keys.reduce((n, k) => n + (errors[k]?.length ?? 0), 0) + other.length;
    setStatus(count === 1 ? 'One setting needs a fix.' : `${count} settings need a fix.`);
    const order: FieldKey[] = ['language', 'totalMinutes', 'questions', 'weights', 'voice'];
    const first = order.find((k) => errors[k]);
    if (first) {
      requestAnimationFrame(() => form.current?.querySelector<HTMLElement>(`#${firstInputOf[first]}`)?.focus());
    }
  }

  async function onSubmit(event: FormEvent) {
    event.preventDefault();
    setFailure(null);
    setStatus('');

    // Trivial input check only: the numbers must be numbers. Every rule (ranges, the sum of the weights) is the server's.
    const numbers: [keyof Draft, FieldKey][] = [
      ['totalMinutes', 'totalMinutes'],
      ['minQuestions', 'questions'],
      ['maxQuestions', 'questions'],
      ['pitchWeight', 'weights'],
      ['interviewWeight', 'weights'],
    ];
    const local: Partial<Record<FieldKey, string[]>> = {};
    for (const [key, field] of numbers) {
      if (!wholeNumber.test(String(draft[key]).trim())) {
        local[field] = ['Write a whole number, such as 30.'];
      }
    }
    if (Object.keys(local).length > 0) {
      showErrors(local, []);
      return;
    }

    const next: AppConfig = {
      ...config,
      language: draft.language,
      budget: {
        ...config.budget,
        totalMinutes: Number(draft.totalMinutes),
        minQuestions: Number(draft.minQuestions),
        maxQuestions: Number(draft.maxQuestions),
      },
      scoreWeights: { pitch: Number(draft.pitchWeight), interview: Number(draft.interviewWeight) },
      voice: { ...config.voice, enabled: draft.voiceEnabled, speakQuestions: draft.speakQuestions },
    };

    setBusy(true);
    try {
      const saved = await api.putConfig(next);
      setFieldErrors({});
      setOtherIssues([]);
      setStatus('Settings saved.');
      onSaved(saved);
    } catch (error) {
      if (error instanceof ApiError && error.status === 422 && error.issues.length > 0) {
        const byField: Partial<Record<FieldKey, string[]>> = {};
        const other: ProblemIssue[] = [];
        for (const issue of error.issues) {
          const field = fieldForPath(issue.path);
          if (field) {
            (byField[field] ??= []).push(issue.message);
          } else {
            other.push(issue);
          }
        }
        showErrors(byField, other);
      } else {
        setFieldErrors({});
        setOtherIssues([]);
        setFailure(error);
      }
    } finally {
      setBusy(false);
    }
  }

  const errorProps = (key: FieldKey) =>
    fieldErrors[key] ? { 'aria-invalid': true as const, 'aria-describedby': `${key}-error` } : {};

  const errorText = (key: FieldKey) =>
    fieldErrors[key] ? (
      <p className="field__error" id={`${key}-error`}>
        {fieldErrors[key]?.join(' ')}
      </p>
    ) : null;

  return (
    <form ref={form} className={`card ${styles.form}`} data-ui="settings" onSubmit={onSubmit} noValidate aria-labelledby="settings-form-h">
      <p className="card-title" id="settings-form-h">Language and budget</p>

      <div className="field">
        <label className="field__label" htmlFor="language">
          Interview language
        </label>
        <select
          id="language"
          className="select"
          value={draft.language}
          onChange={(e) => set('language', e.target.value)}
          {...errorProps('language')}
        >
          <option value="en">English</option>
          <option value="pt-BR">Portuguese (Brazil)</option>
        </select>
        {errorText('language')}
      </div>

      <div className="field">
        <label className="field__label" htmlFor="total-minutes">
          Target minutes
        </label>
        <input
          id="total-minutes"
          className="input"
          inputMode="numeric"
          value={draft.totalMinutes}
          onChange={(e) => set('totalMinutes', e.target.value)}
          {...errorProps('totalMinutes')}
        />
        {errorText('totalMinutes')}
      </div>

      <fieldset className={styles.group}>
        <legend className="field__label">Questions</legend>
        <div className={styles.pair}>
          <div className="field">
            <label className="field__hint" htmlFor="min-questions">
              Minimum
            </label>
            <input
              id="min-questions"
              className="input"
              inputMode="numeric"
              value={draft.minQuestions}
              onChange={(e) => set('minQuestions', e.target.value)}
              {...errorProps('questions')}
            />
          </div>
          <div className="field">
            <label className="field__hint" htmlFor="max-questions">
              Maximum
            </label>
            <input
              id="max-questions"
              className="input"
              inputMode="numeric"
              value={draft.maxQuestions}
              onChange={(e) => set('maxQuestions', e.target.value)}
              {...errorProps('questions')}
            />
          </div>
        </div>
        {errorText('questions')}
      </fieldset>

      <fieldset className={styles.group}>
        <legend className="field__label">Score weights</legend>
        <p className="field__hint">Pitch and interview add up to 100.</p>
        <div className={styles.pair}>
          <div className="field">
            <label className="field__hint" htmlFor="pitch-weight">
              Pitch
            </label>
            <input
              id="pitch-weight"
              className="input"
              inputMode="numeric"
              value={draft.pitchWeight}
              onChange={(e) => set('pitchWeight', e.target.value)}
              {...errorProps('weights')}
            />
          </div>
          <div className="field">
            <label className="field__hint" htmlFor="interview-weight">
              Interview
            </label>
            <input
              id="interview-weight"
              className="input"
              inputMode="numeric"
              value={draft.interviewWeight}
              onChange={(e) => set('interviewWeight', e.target.value)}
              {...errorProps('weights')}
            />
          </div>
        </div>
        {errorText('weights')}
      </fieldset>

      <fieldset className={styles.group}>
        <legend className="field__label">Voice</legend>
        <label className="check">
          <input
            id="voice-enabled"
            type="checkbox"
            checked={draft.voiceEnabled}
            onChange={(e) => set('voiceEnabled', e.target.checked)}
            {...errorProps('voice')}
          />
          <span>Answer the pitch by voice</span>
        </label>
        <label className="check">
          <input
            id="speak-questions"
            type="checkbox"
            checked={draft.speakQuestions}
            onChange={(e) => set('speakQuestions', e.target.checked)}
          />
          <span>Read the pitch question aloud</span>
        </label>
        {errorText('voice')}
      </fieldset>

      {otherIssues.length > 0 ? (
        <ul className={`notice notice--bad ${styles.issues}`}>
          {otherIssues.map((issue, i) => (
            <li key={i}>
              {issue.path ? <code>{issue.path}</code> : null}
              {issue.path ? ': ' : null}
              {issue.message}
            </li>
          ))}
        </ul>
      ) : null}
      {failure ? <ErrorNotice error={failure} title="The settings were not saved" /> : null}

      <div className="btn-row">
        <button type="submit" className="btn btn--primary" disabled={busy}>
          Save settings
        </button>
      </div>
      <p className={styles.formStatus} role="status">
        {status}
      </p>
    </form>
  );
}
