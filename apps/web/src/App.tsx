import { useState } from 'react';
import { NavLink, Outlet } from 'react-router';
import { applyTheme, currentTheme, type Theme } from './theme';

export function App() {
  const [theme, setTheme] = useState<Theme>(currentTheme);
  const toggle = () => {
    const next: Theme = theme === 'dark' ? 'light' : 'dark';
    applyTheme(next);
    setTheme(next);
  };
  return (
    <>
      <a className="skip" href="#main">Skip to content</a>
      <header className="topbar">
        <NavLink to="/worklist" className="brand" aria-label="CareLoop clinician home">
          <span className="brand-mark" aria-hidden="true" />
          CareLoop
        </NavLink>
        <nav aria-label="Primary">
          <NavLink to="/worklist">Worklist</NavLink>
          <NavLink to="/journeys">Patient journeys</NavLink>
        </nav>
        <div className="topbar-right">
          <span className="synthetic" title="Every record on this screen is synthetic">Synthetic data</span>
          <button type="button" className="ghost" onClick={toggle} aria-pressed={theme === 'dark'}>
            {theme === 'dark' ? 'Light mode' : 'Dark mode'}
          </button>
        </div>
      </header>
      <main id="main" className="page">
        <Outlet />
      </main>
    </>
  );
}
