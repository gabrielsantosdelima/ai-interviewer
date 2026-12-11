// Entry of the static review build (vite.review.config.ts): one page per screen, on fixture data, no backend.
import { StrictMode } from 'react';
import { createRoot } from 'react-dom/client';
import { MemoryRouter } from 'react-router-dom';
import { ApiProvider } from '../api/ApiContext';
import { FixtureApiClient, type FixtureScenario } from '../api/FixtureApiClient';
import { fixturePitchFinals } from '../api/fixtures';
import { App } from '../App';
import { FakeSpeechRecognizer } from '../voice/FakeSpeechRecognizer';
import { VoiceProvider, type PitchPreset, type VoiceEnv } from '../voice/VoiceContext';
import '../styles/tokens.css';
import '../styles/base.css';

const meta = (name: string) => document.querySelector<HTMLMetaElement>(`meta[name="${name}"]`)?.content;
const route = meta('review-route') ?? '/';
const scenario = (meta('review-scenario') ?? 'default') as FixtureScenario;
const pitchState = meta('review-pitch');

let preset: PitchPreset | undefined;
if (pitchState === 'consent') preset = { state: 'consent' };
if (pitchState === 'review') preset = { state: 'review', raw: fixturePitchFinals.join(' '), seconds: 84 };

// A scripted recognizer stands in for the microphone: Start recording plays Sam Carter's fictional pitch.
const voice: VoiceEnv = {
  supported: true,
  createRecognizer: () => new FakeSpeechRecognizer({ script: fixturePitchFinals }),
  speaker: null,
  preset,
};

createRoot(document.getElementById('root')!).render(
  <StrictMode>
    <ApiProvider client={new FixtureApiClient(scenario)}>
      <VoiceProvider env={voice}>
        <MemoryRouter initialEntries={[route]}>
          <App />
        </MemoryRouter>
      </VoiceProvider>
    </ApiProvider>
  </StrictMode>,
);
