import type { ReactNode } from 'react';
import { Link, NavLink } from 'react-router-dom';
import { ThemeToggle } from './ThemeToggle';
import styles from './AppShell.module.css';

const navItems = [
  { to: '/setup', label: 'Setup' },
  { to: '/', label: 'Attempt', end: true },
  { to: '/history', label: 'History' },
];

/** The header (product name, navigation, skip link), the interviewer's side of the table, and the main landmark. */
export function AppShell({ children }: { children: ReactNode }) {
  return (
    <>
      <div className={styles.pen} aria-hidden="true" />
      <header className={styles.header}>
        <a className="skip-link" href="#main">
          Skip to content
        </a>
        <Link to="/" className={styles.brand}>
          ai-interviewer
        </Link>
        <div className={styles.tools}>
          <nav aria-label="Main">
            <ul className={styles.nav}>
              {navItems.map((item) => (
                <li key={item.to}>
                  <NavLink to={item.to} end={item.end} className={styles.navLink}>
                    {item.label}
                  </NavLink>
                </li>
              ))}
            </ul>
          </nav>
          <ThemeToggle />
        </div>
      </header>
      <main id="main">{children}</main>
    </>
  );
}
