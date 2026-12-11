import type { ReactNode } from 'react';
import { Link, NavLink } from 'react-router-dom';
import styles from './AppShell.module.css';

const navItems = [
  { to: '/setup', label: 'Setup' },
  { to: '/', label: 'Attempt', end: true },
  { to: '/history', label: 'History' },
];

/** The header (product name, navigation, skip link) and the main landmark the screens fill with sections. */
export function AppShell({ children }: { children: ReactNode }) {
  return (
    <>
      <header className={`nav ${styles.header}`}>
        <div className={`wrap ${styles.bar}`}>
          <a className="skip-link" href="#main">
            Skip to content
          </a>
          <Link to="/" className={styles.brand}>
            ai-interviewer
          </Link>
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
        </div>
      </header>
      <main id="main">{children}</main>
    </>
  );
}
