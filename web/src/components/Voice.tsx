import { useEffect, useRef, useState, type ReactNode } from 'react';
import styles from './Voice.module.css';

/** Long questions step down in size, so the whole of one is read without scrolling. */
function sizeOf(text: string): string | undefined {
  if (text.length > 260) return styles.long;
  if (text.length > 110) return styles.medium;
  return undefined;
}

/** The text cut at its spaces, kept as they are, with the moment (ms) each word is said. */
function pacedWords(text: string): { part: string; at: number | null }[] {
  const parts = text.split(/(\s+)/);
  // The whole line takes about 1.6 s at most: a long question must not make anyone wait for its end.
  const beat = Math.min(70, 1400 / Math.max(1, parts.length / 2));
  let at = 200;
  return parts.map((part) => {
    if (!/\S/.test(part)) return { part, at: null };
    const word = { part, at: Math.round(at) };
    at += /[.,:;?!]$/.test(part) ? beat * 2.5 : beat;
    return word;
  });
}

/**
 * Something the interviewer says. It arrives word by word at the pace of speech, with a breath after punctuation, while
 * the table edge moves over to the candidate. CSS only: nothing touches the DOM after the render, so the text on the page
 * is the recorded one, character for character, at every moment.
 */
export function Spoken({ text, as: Tag = 'p', testId }: { text: string; as?: 'p' | 'h1'; testId?: string }) {
  return (
    <Tag key={text} className={`${styles.spoken} ${sizeOf(text) ?? ''}`} data-testid={testId}>
      {pacedWords(text).map(({ part, at }, i) =>
        at === null ? (
          part
        ) : (
          <span key={i} style={{ animationDelay: `${at}ms` }}>
            {part}
          </span>
        ),
      )}
    </Tag>
  );
}

/** Words quoted literally, marked with a highlighter that is drawn when they come into view. */
export function Quote({ children, source }: { children: ReactNode; source?: string }) {
  const mark = useRef<HTMLElement>(null);
  const [seen, setSeen] = useState(() => typeof IntersectionObserver === 'undefined');

  useEffect(() => {
    if (seen || !mark.current) return;
    const observer = new IntersectionObserver(
      (entries) => {
        if (entries.some((entry) => entry.isIntersecting)) setSeen(true);
      },
      { rootMargin: '0px 0px -12% 0px' },
    );
    observer.observe(mark.current);
    return () => observer.disconnect();
  }, [seen]);

  return (
    <figure className={styles.quote}>
      {source ? <figcaption className="meta">{source}</figcaption> : null}
      <blockquote>
        <span ref={mark} className={`${styles.mark} ${seen ? styles.drawn : ''}`}>
          {children}
        </span>
      </blockquote>
    </figure>
  );
}

/** The interviewer writing notes: a pen line that keeps going while a job runs. */
export function TakingNotes({ label }: { label: string }) {
  return (
    <div className={styles.notes}>
      <svg viewBox="0 0 320 60" aria-hidden="true" focusable="false">
        <path
          pathLength="1"
          d="M4 36c10-26 22-26 18-4s8 16 16-2 16-22 14-2 8 18 16 2 10-14 14-4 12 8 18-2 14-26 16-8-4 28 6 18 14-24 22-20 0 20 10 16 16-18 24-16 2 18 12 16 14-20 22-18 4 20 14 14 12-22 22-16 2 18 14 14 22-10 38-14"
        />
      </svg>
      <p>{label}</p>
    </div>
  );
}
