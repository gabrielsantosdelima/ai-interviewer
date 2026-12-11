import type { ReactNode } from 'react';
import styles from './Section.module.css';

/**
 * One part of a screen: a top-level `<section>` of `<main>` with exactly one `.wrap` inside, its heading first. Screens
 * are built only from these, so every block sits on the same left and right lines.
 */
export function Section({
  labelledBy,
  head = false,
  className,
  visual,
  children,
}: {
  labelledBy: string;
  /** The screen's head: the h1 and its line. */
  head?: boolean;
  className?: string;
  /** A real piece of the screen's UI shown under the head, across the full container. */
  visual?: ReactNode;
  children: ReactNode;
}) {
  return (
    <section className={head ? styles.head : styles.section} aria-labelledby={labelledBy}>
      <div className={`wrap ${styles.inner} ${className ?? ''}`}>{head ? <div className="hero-text">{children}</div> : children}{visual ?? null}</div>
    </section>
  );
}
