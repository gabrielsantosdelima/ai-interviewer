import { useRef, useState, type DragEvent } from 'react';
import { useApi } from '../../api/ApiContext';
import type { CvImportResult, CvView } from '../../api/types';
import { ErrorNotice } from '../../components/ErrorNotice';
import styles from './Setup.module.css';

const accepted = '.pdf,.docx,.txt,.md';

export function CvSection({ cv, onImported }: { cv: CvView | null; onImported: (cv: CvView) => void }) {
  const api = useApi();
  const fileInput = useRef<HTMLInputElement>(null);
  const pasteArea = useRef<HTMLTextAreaElement>(null);
  const [dragging, setDragging] = useState(false);
  const [pasting, setPasting] = useState(false);
  const [pasted, setPasted] = useState('');
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<unknown>(null);
  const [result, setResult] = useState<CvImportResult | null>(null);
  const [confirmed, setConfirmed] = useState(false);

  async function runImport(action: () => Promise<CvImportResult>) {
    setBusy(true);
    setError(null);
    setResult(null);
    try {
      const imported = await action();
      setResult(imported);
      setConfirmed(false);
      setPasting(false);
      setPasted('');
      const fresh = await api.getCv();
      if (fresh) {
        onImported(fresh);
      }
    } catch (e) {
      setError(e);
    } finally {
      setBusy(false);
    }
  }

  function importFile(file: File | undefined) {
    if (file) {
      void runImport(() => api.uploadCv(file));
    }
  }

  function onDrop(event: DragEvent<HTMLDivElement>) {
    event.preventDefault();
    setDragging(false);
    importFile(event.dataTransfer.files[0]);
  }

  function openPaste() {
    setPasting(true);
    setConfirmed(false);
    // Focus the field once it is rendered.
    requestAnimationFrame(() => pasteArea.current?.focus());
  }

  return (
    <div className={`${styles.split} ${styles.splitWideRight}`}>
      <div className="card" data-ui="cv-import">
        <p className="card-title">Import a CV</p>
        <div
          className={`${styles.drop} ${dragging ? styles.dropActive : ''}`}
          onDragOver={(event) => {
            event.preventDefault();
            setDragging(true);
          }}
          onDragLeave={() => setDragging(false)}
          onDrop={onDrop}
        >
          <p>Drop a PDF, DOCX, TXT or MD file here, up to 20 MB.</p>
          <div className="btn-row">
            <button type="button" className="btn btn--secondary" onClick={() => fileInput.current?.click()} disabled={busy}>
              Choose a CV file
            </button>
            <button type="button" className="btn btn--secondary" onClick={openPaste} disabled={busy}>
              Paste CV text
            </button>
          </div>
          <input
            ref={fileInput}
            type="file"
            accept={accepted}
            hidden
            aria-label="CV file"
            onChange={(event) => {
              importFile(event.target.files?.[0]);
              event.target.value = '';
            }}
          />
        </div>

        {pasting ? (
          <form
            className={styles.paste}
            onSubmit={(event) => {
              event.preventDefault();
              void runImport(() => api.importCvText(pasted));
            }}
          >
            <div className="field">
              <label className="field__label" htmlFor="cv-text">
                CV text
              </label>
              <textarea
                id="cv-text"
                ref={pasteArea}
                className="textarea"
                value={pasted}
                onChange={(event) => setPasted(event.target.value)}
              />
            </div>
            <div className="btn-row">
              <button type="submit" className="btn btn--secondary" disabled={busy}>
                Import pasted text
              </button>
            </div>
          </form>
        ) : null}

        <div className={styles.feedback} role="status">
          {busy ? <p>Importing…</p> : null}
          {result ? (
            <p>
              Imported <strong>{result.meta.sourceName}</strong>: {result.meta.words} words.
            </p>
          ) : null}
        </div>
        {error ? <ErrorNotice error={error} title="The CV was not imported" /> : null}
        {result && result.hits.length > 0 ? (
          <div className="notice notice--bad">
            <p className="field__label">Text in the CV that reads like an instruction to the model</p>
            <p>It is treated as data and ignored.</p>
            <ul className={styles.hits}>
              {result.hits.map((hit, i) => (
                <li key={i}>
                  <q>{hit.snippet}</q> <span className="muted">(matched “{hit.term}”)</span>
                </li>
              ))}
            </ul>
          </div>
        ) : null}
      </div>

      <div className="card" data-ui="cv-text">
        <p className="card-title">Extracted text</p>
        {cv ? (
          <>
            <p className="meta">
              {cv.meta.sourceName} · {cv.meta.format.toUpperCase()} · {cv.meta.pages} {cv.meta.pages === 1 ? 'page' : 'pages'}{' '}
              · {cv.meta.words} words
            </p>
            <pre className={styles.preview} tabIndex={0} role="region" aria-label="CV text preview">
              {cv.text}
            </pre>
            {confirmed ? (
              <p role="status" className={styles.confirmed}>
                You confirmed this text. The interview questions come from it.
              </p>
            ) : (
              <div className="btn-row">
                <button type="button" className="btn btn--primary" onClick={() => setConfirmed(true)}>
                  Text looks right
                </button>
                <button type="button" className="btn btn--secondary" onClick={openPaste}>
                  Paste it instead
                </button>
              </div>
            )}
          </>
        ) : (
          <p>No CV imported yet. The text the interviewer reads appears here after the import.</p>
        )}
      </div>
    </div>
  );
}
