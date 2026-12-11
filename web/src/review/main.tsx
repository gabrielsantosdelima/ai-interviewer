// Entry of the static review build (vite.review.config.ts): one page per screen, on fixture data, no backend.
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router-dom';
import { ApiProvider } from '../api/ApiContext';
import { FixtureApiClient, type FixtureScenario } from '../api/FixtureApiClient';
import { App } from '../App';
import '../styles/tokens.css';
import '../styles/base.css';

const meta = (name: string) => document.querySelector<HTMLMetaElement>(`meta[name="${name}"]`)?.content;
const route = meta('review-route') ?? '/';
const scenario = (meta('review-scenario') ?? 'default') as FixtureScenario;

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ApiProvider client={new FixtureApiClient(scenario)}>
      <MemoryRouter initialEntries={[route]}>
        <App />
      </MemoryRouter>
    </ApiProvider>
  </StrictMode>,
);
