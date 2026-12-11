import type { Page } from '@playwright/test';

/** How the page's speech recognition behaves: it speaks a script, refuses the microphone, or does not exist. */
export type SpeechMode = 'script' | 'not-allowed' | 'absent';

export const spokenSentences = [
  'I am a backend engineer with eight years of experience in payment systems',
  'I led a team of five and moved a monolith to event driven services',
];

/** Replaces window.SpeechRecognition before the app loads (there is no microphone in CI). */
export async function installSpeech(page: Page, mode: SpeechMode, sentences: string[] = spokenSentences) {
  await page.addInitScript(
    ({ mode, sentences }) => {
      const w = window as unknown as Record<string, unknown>;
      if (mode === 'absent') {
        Object.defineProperty(window, 'SpeechRecognition', { value: undefined, configurable: true });
        Object.defineProperty(window, 'webkitSpeechRecognition', { value: undefined, configurable: true });
        return;
      }

      class FakeRecognition {
        continuous = false;
        interimResults = false;
        lang = '';
        onresult: ((event: unknown) => void) | null = null;
        onerror: ((event: { error: string }) => void) | null = null;
        onend: (() => void) | null = null;
        private timers: number[] = [];

        start() {
          if (mode === 'not-allowed') {
            this.timers.push(
              window.setTimeout(() => {
                this.onerror?.({ error: 'not-allowed' });
                this.onend?.();
              }, 100),
            );
            return;
          }
          sentences.forEach((sentence, i) => {
            const words = sentence.split(' ');
            this.timers.push(window.setTimeout(() => this.emit(words.slice(0, 4).join(' '), false), 400 + i * 1000));
            this.timers.push(window.setTimeout(() => this.emit(i === 0 ? sentence : ` ${sentence}`, true), 800 + i * 1000));
          });
        }

        stop() {
          this.timers.forEach(clearTimeout);
          this.timers = [];
          window.setTimeout(() => this.onend?.(), 50);
        }

        abort() {
          this.stop();
        }

        private emit(transcript: string, isFinal: boolean) {
          const result = { isFinal, 0: { transcript } };
          this.onresult?.({ resultIndex: 0, results: { length: 1, 0: result } });
        }
      }

      w.SpeechRecognition = FakeRecognition;
      w.webkitSpeechRecognition = FakeRecognition;
    },
    { mode, sentences },
  );
}
