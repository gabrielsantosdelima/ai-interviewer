import { useSyncExternalStore } from 'react';
import styles from './AppShell.module.css';

type Theme = 'light' | 'dark';

const listeners = new Set<() => void>();
const systemDark = () => window.matchMedia?.('(prefers-color-scheme: dark)');

function current(): Theme {
  const chosen = document.documentElement.dataset.theme;
  if (chosen === 'light' || chosen === 'dark') return chosen;
  return systemDark()?.matches ? 'dark' : 'light';
}

function subscribe(listener: () => void) {
  const system = systemDark();
  listeners.add(listener);
  system?.addEventListener?.('change', listener);
  return () => {
    listeners.delete(listener);
    system?.removeEventListener?.('change', listener);
  };
}

function choose(theme: Theme) {
  document.documentElement.dataset.theme = theme;
  try {
    localStorage.setItem('theme', theme);
  } catch {
    // Storage is blocked: the choice lasts until the page closes.
  }
  for (const listener of listeners) listener();
}

/** Follows the system until it is used; then the choice is kept in this browser. */
export function ThemeToggle() {
  const theme = useSyncExternalStore(subscribe, current);
  const next: Theme = theme === 'dark' ? 'light' : 'dark';
  return (
    <button type="button" className={styles.theme} onClick={() => choose(next)} aria-label={`Switch to ${next} mode`} title={`Switch to ${next} mode`}>
      <svg viewBox="0 0 20 20" aria-hidden="true" focusable="false">
        <circle cx="10" cy="10" r="7.5" fill="none" stroke="currentColor" strokeWidth="2" />
        <path d="M10 2.5a7.5 7.5 0 0 1 0 15z" fill="currentColor" />
      </svg>
    </button>
  );
}
