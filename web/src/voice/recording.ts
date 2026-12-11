import type { SpeechRecognizerPort } from './speechRecognizer';

/** Limits of a spoken answer (spec 1.3): a warning at 4:30, an automatic stop at 5:00, under 3 s is discarded. */
export const WARN_AT_SECONDS = 270;
export const LIMIT_SECONDS = 300;
export const MIN_MS = 3000;
/** How long Stop waits for the last final result (or `onend`). */
export const STOP_WAIT_MS = 2000;

/** Why the review opened with a warning. */
export type ReviewNotice = 'network' | 'no-speech' | 'interrupted' | 'limit';

/**
 * The recording part of the pitch room's state machine (idle → listening → review; the room adds consent, typing and
 * submitted around it). Text already recognized survives every error.
 */
export type RecorderState =
  | { kind: 'idle'; tooShort: boolean }
  | { kind: 'listening'; finals: string; interim: string; elapsed: number; warning: boolean; stopping: boolean }
  | { kind: 'review'; raw: string; seconds: number; notice: ReviewNotice | null }
  | { kind: 'error'; error: 'mic-blocked' | 'no-mic'; captured: string };

export const idleState: RecorderState = { kind: 'idle', tooShort: false };

/** "m:ss" of a number of seconds. */
export function clock(seconds: number): string {
  const s = Math.max(0, Math.floor(seconds));
  return `${Math.floor(s / 60)}:${String(s % 60).padStart(2, '0')}`;
}

/** Finals joined with one space, trimmed (the client's ForStorage; the Core normalizes again). */
export function joinFinals(finals: string[]): string {
  return finals
    .map((f) => f.trim())
    .filter(Boolean)
    .join(' ')
    .trim();
}

/**
 * Drives one recognizer per recording. While listening, a spontaneous `onend` (silence, the browser's own limit) starts
 * it again and the finals keep adding up; Stop waits for `onend` (the last final comes before it) for at most 2 s. The
 * duration is the wall clock from start to stop.
 */
export class Recorder {
  private port: SpeechRecognizerPort | null = null;
  private finals: string[] = [];
  private interim = '';
  private startedAt = 0;
  private stoppedAt = 0;
  private stopping = false;
  private ticker: ReturnType<typeof setInterval> | null = null;
  private stopTimer: ReturnType<typeof setTimeout> | null = null;
  private state: RecorderState = idleState;

  constructor(
    private readonly create: () => SpeechRecognizerPort,
    private readonly onChange: (state: RecorderState) => void,
  ) {}

  get current(): RecorderState {
    return this.state;
  }

  /** Text recognized so far (finals only). */
  get captured(): string {
    return joinFinals(this.finals);
  }

  start(): void {
    this.dispose();
    this.finals = [];
    this.interim = '';
    this.stopping = false;
    this.stoppedAt = 0;
    this.pendingNotice = null;
    const port = this.create();
    this.port = port;
    port.onfinal = (text) => {
      if (this.port !== port) return;
      this.finals.push(text);
      this.interim = '';
      this.emitListening();
    };
    port.oninterim = (text) => {
      if (this.port !== port) return;
      this.interim = text;
      this.emitListening();
    };
    port.onerror = (code) => {
      if (this.port === port) this.handleError(code);
    };
    port.onend = () => {
      if (this.port !== port) return;
      this.promoteInterim(); // the guess is the last word heard before the end: keep it
      if (this.stopping) {
        this.finish(null);
        return;
      }
      this.emitListening();
      try {
        port.start(); // the browser ended by itself: keep recording
      } catch {
        this.stoppedAt = Date.now();
        this.finish('interrupted');
      }
    };

    this.startedAt = Date.now();
    try {
      port.start();
    } catch {
      this.port = null;
      this.set({ kind: 'error', error: 'mic-blocked', captured: '' });
      return;
    }
    this.ticker = setInterval(() => this.tick(), 250);
    this.emitListening();
  }

  /** Stop: ask the recognizer to stop and wait for its last final, at most {@link STOP_WAIT_MS}. */
  stop(notice: ReviewNotice | null = null): void {
    if (!this.port || this.stopping) return;
    this.stopping = true;
    this.stoppedAt = Date.now();
    this.clearTicker();
    this.emitListening();
    const port = this.port;
    this.stopTimer = setTimeout(() => {
      if (this.port !== port) return;
      this.promoteInterim(); // no final came in time: keep the last guess rather than lose the words
      this.finish(notice);
    }, STOP_WAIT_MS);
    this.pendingNotice = notice;
    port.stop();
  }

  /** Back to idle, dropping what was recognized (Record again, Type instead). */
  reset(): void {
    this.dispose();
    this.set(idleState);
  }

  /** Stops listening at once without a state change (unmount). */
  dispose(): void {
    this.clearTicker();
    if (this.stopTimer) clearTimeout(this.stopTimer);
    this.stopTimer = null;
    const port = this.port;
    this.port = null;
    if (port) {
      try {
        port.abort();
      } catch {
        // already ended
      }
    }
  }

  private pendingNotice: ReviewNotice | null = null;

  /** Moves the pending interim into the finals (joined with one space later) and clears it. */
  private promoteInterim() {
    if (this.interim.trim()) this.finals.push(this.interim);
    this.interim = '';
  }

  private tick() {
    const elapsed = (Date.now() - this.startedAt) / 1000;
    if (elapsed >= LIMIT_SECONDS) {
      this.stop('limit');
      return;
    }
    this.emitListening();
  }

  private handleError(code: string) {
    switch (code) {
      case 'no-speech':
        return; // silence: onend follows and restarts the recognizer
      case 'aborted':
        if (this.stopping) return;
        this.stoppedAt = Date.now();
        return this.finish('interrupted');
      case 'network':
        this.stoppedAt = Date.now();
        return this.finish('network');
      case 'not-allowed':
      case 'service-not-allowed':
        return this.fail('mic-blocked');
      case 'audio-capture':
        return this.fail('no-mic');
      default:
        this.stoppedAt = Date.now();
        return this.finish('interrupted');
    }
  }

  private fail(error: 'mic-blocked' | 'no-mic') {
    const captured = this.captured;
    this.dispose();
    this.set({ kind: 'error', error, captured });
  }

  /** Ends the recording: under 3 s is discarded; otherwise the review gets the finals and the measured seconds. */
  private finish(notice: ReviewNotice | null) {
    const raw = this.captured;
    const ms = (this.stoppedAt || Date.now()) - this.startedAt;
    const given = notice ?? this.pendingNotice;
    this.dispose();
    this.pendingNotice = null;
    const failed = given === 'network' || given === 'interrupted';
    if (ms < MIN_MS && !(failed && raw)) {
      this.set({ kind: 'idle', tooShort: true });
      return;
    }
    const seconds = Math.min(LIMIT_SECONDS, Math.max(1, Math.round(ms / 1000)));
    this.set({ kind: 'review', raw, seconds, notice: given ?? (raw ? null : 'no-speech') });
  }

  private emitListening() {
    const elapsed = Math.min(LIMIT_SECONDS, ((this.stopping ? this.stoppedAt : Date.now()) - this.startedAt) / 1000);
    this.set({
      kind: 'listening',
      finals: this.captured,
      interim: this.interim,
      elapsed,
      warning: elapsed >= WARN_AT_SECONDS,
      stopping: this.stopping,
    });
  }

  private clearTicker() {
    if (this.ticker) clearInterval(this.ticker);
    this.ticker = null;
  }

  private set(state: RecorderState) {
    this.state = state;
    this.onChange(state);
  }
}
