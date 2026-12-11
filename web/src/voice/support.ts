/**
 * Whether this browser can transcribe a spoken answer: the Web Speech API (`SpeechRecognition`, or the prefixed
 * `webkitSpeechRecognition` of Chrome and Edge) in a secure context. Feature detection only; nothing is started here.
 */
export function supportsVoiceAnswers(win: Window = window): boolean {
  const w = win as Window & { SpeechRecognition?: unknown; webkitSpeechRecognition?: unknown };
  const api = w.SpeechRecognition ?? w.webkitSpeechRecognition;
  return typeof api === 'function' && win.isSecureContext !== false;
}

/** The consent notice shown before the first recording and on the Setup screen (spec 1.3). */
export const speechConsentNotice =
  "Your voice is sent to your browser's speech service to be transcribed; nothing is stored by ai-interviewer.";

export const voiceUnsupportedNote = 'Voice answers need Chrome or Edge. You can type your answer instead.';
