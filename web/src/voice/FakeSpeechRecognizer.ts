import type { SpeechRecognizerPort } from './speechRecognizer';

/**
 * A scriptable recognizer for the tests and the review build: the test emits interim and final results, a spontaneous
 * `onend` and errors on command. With a `script`, each start plays the sentences (an interim, then its final) one step
 * apart, and stop ends the recording shortly after, like the browser does.
 */
export class FakeSpeechRecognizer implements SpeechRecognizerPort {
  onfinal: ((text: string) => void) | null = null;
  oninterim: ((text: string) => void) | null = null;
  onerror: ((code: string) => void) | null = null;
  onend: (() => void) | null = null;

  starts = 0;
  stops = 0;
  aborts = 0;
  running = false;

  private readonly script: string[];
  private readonly stepMs: number;
  private timers: ReturnType<typeof setTimeout>[] = [];

  constructor(options: { script?: string[]; stepMs?: number } = {}) {
    this.script = options.script ?? [];
    this.stepMs = options.stepMs ?? 600;
  }

  start(): void {
    if (this.running) throw new Error('already started');
    this.starts++;
    this.running = true;
    if (this.starts === 1) {
      this.script.forEach((sentence, i) => {
        const words = sentence.split(' ');
        this.later(this.stepMs * (2 * i + 1), () => this.emitInterim(words.slice(0, Math.ceil(words.length / 2)).join(' ')));
        this.later(this.stepMs * (2 * i + 2), () => this.emitFinal(sentence));
      });
    }
  }

  stop(): void {
    this.stops++;
    if (this.script.length > 0) {
      this.clear();
      this.later(50, () => this.emitEnd());
    }
  }

  abort(): void {
    this.aborts++;
    this.clear();
    this.running = false;
  }

  emitInterim(text: string): void {
    this.oninterim?.(text);
  }

  emitFinal(text: string): void {
    this.oninterim?.('');
    this.onfinal?.(text);
  }

  emitError(code: string): void {
    this.onerror?.(code);
  }

  /** The browser stopped: after stop(), or by itself (silence, internal limit). */
  emitEnd(): void {
    this.running = false;
    this.onend?.();
  }

  private later(ms: number, fn: () => void) {
    this.timers.push(setTimeout(fn, ms));
  }

  private clear() {
    this.timers.forEach(clearTimeout);
    this.timers = [];
  }
}
