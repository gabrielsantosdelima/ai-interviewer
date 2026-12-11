import { createContext, useContext, useMemo, type ReactNode } from 'react';
import { createWebSpeechRecognizer, type SpeechRecognizerPort } from './speechRecognizer';
import { supportsVoiceAnswers } from './support';
import { browserSpeaker, type Speaker } from './tts';

/** Where the pitch room starts, for the static review pages only (the app always starts from the Core's state). */
export type PitchPreset = { state: 'consent' } | { state: 'review'; raw: string; seconds: number };

/** The browser's voice capabilities, replaceable by fakes in the tests and the review build. */
export interface VoiceEnv {
  supported: boolean;
  createRecognizer(lang: string): SpeechRecognizerPort;
  speaker: Speaker | null;
  preset?: PitchPreset;
}

export function browserVoiceEnv(): VoiceEnv {
  return {
    supported: supportsVoiceAnswers(),
    createRecognizer: (lang) => createWebSpeechRecognizer(lang),
    speaker: browserSpeaker(),
  };
}

const VoiceContext = createContext<VoiceEnv | null>(null);

export function VoiceProvider({ env, children }: { env: VoiceEnv; children: ReactNode }) {
  return <VoiceContext.Provider value={env}>{children}</VoiceContext.Provider>;
}

/** The provided env, or the real browser one. */
export function useVoiceEnv(): VoiceEnv {
  const provided = useContext(VoiceContext);
  const browser = useMemo(() => (provided ? null : browserVoiceEnv()), [provided]);
  return provided ?? browser!;
}
