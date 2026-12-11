/**
 * The browser's speech recognizer behind a small port (spec 1.3), so the pitch room and the tests never touch the Web
 * Speech API directly. One port is one recording: it may be started again after a spontaneous `onend`.
 */
export interface SpeechRecognizerPort {
  /** A final result: text that will not change any more. */
  onfinal: ((text: string) => void) | null;
  /** The current interim guess (replaces the previous one; empty when there is none). */
  oninterim: ((text: string) => void) | null;
  /** The API's error code: not-allowed, service-not-allowed, audio-capture, network, no-speech, aborted... */
  onerror: ((code: string) => void) | null;
  /** The recognizer stopped, on request or by itself after silence or its internal limit. */
  onend: (() => void) | null;
  start(): void;
  stop(): void;
  abort(): void;
}

/** `lang` of the recognizer and of the spoken question for a session language. */
export function speechLang(language: string): string {
  return language === 'pt-BR' ? 'pt-BR' : 'en-US';
}

// The slice of the Web Speech API used here (the prefixed Chrome/Edge constructor has the same shape).
interface WebSpeechResult {
  readonly isFinal: boolean;
  readonly 0: { readonly transcript: string };
}

interface WebSpeechEvent {
  readonly resultIndex: number;
  readonly results: { readonly length: number; readonly [index: number]: WebSpeechResult };
}

interface WebSpeechRecognition {
  continuous: boolean;
  interimResults: boolean;
  lang: string;
  onresult: ((event: WebSpeechEvent) => void) | null;
  onerror: ((event: { error: string }) => void) | null;
  onend: (() => void) | null;
  start(): void;
  stop(): void;
  abort(): void;
}

type WebSpeechConstructor = new () => WebSpeechRecognition;

/** The real recognizer: continuous, with interim results, in the session's language. */
export function createWebSpeechRecognizer(lang: string, win: Window = window): SpeechRecognizerPort {
  const w = win as Window & { SpeechRecognition?: WebSpeechConstructor; webkitSpeechRecognition?: WebSpeechConstructor };
  const Ctor = w.SpeechRecognition ?? w.webkitSpeechRecognition;
  if (!Ctor) {
    throw new Error('speech recognition is not available in this browser');
  }
  const recognition = new Ctor();
  recognition.continuous = true;
  recognition.interimResults = true;
  recognition.lang = lang;

  const port: SpeechRecognizerPort = {
    onfinal: null,
    oninterim: null,
    onerror: null,
    onend: null,
    start: () => recognition.start(),
    stop: () => recognition.stop(),
    abort: () => recognition.abort(),
  };

  recognition.onresult = (event) => {
    let interim = '';
    for (let i = event.resultIndex; i < event.results.length; i++) {
      const result = event.results[i]!;
      const text = result[0].transcript;
      if (result.isFinal) {
        port.onfinal?.(text);
      } else {
        interim += text;
      }
    }
    port.oninterim?.(interim);
  };
  recognition.onerror = (event) => port.onerror?.(event.error);
  recognition.onend = () => port.onend?.();
  return port;
}
