/**
 * Speaks a recorded question with `speechSynthesis` (spec 1.3): in the session's language, a voice that runs on this
 * device first; a network voice only with the speech-service consent; with no acceptable voice it stays silent and the
 * text on screen is the question. The room calls it only after the question was recorded, and cancels it when the
 * recording starts.
 */
export interface VoiceLike {
  lang: string;
  localService: boolean;
  default?: boolean;
}

export interface SynthLike {
  getVoices(): VoiceLike[];
  speak(utterance: SpeechSynthesisUtterance): void;
  cancel(): void;
  addEventListener?(type: 'voiceschanged', listener: () => void): void;
  removeEventListener?(type: 'voiceschanged', listener: () => void): void;
}

export interface Speaker {
  /** Starts speaking; false when no acceptable voice exists (nothing is said). */
  speak(text: string, lang: string, allowNetwork: boolean): boolean;
  cancel(): void;
}

/** The voice to use: same language (exact tag, then language prefix), local first, network only when allowed. */
export function pickVoice<V extends VoiceLike>(voices: V[], lang: string, allowNetwork: boolean): V | null {
  const prefix = (lang.split('-')[0] ?? lang).toLowerCase();
  const tag = lang.toLowerCase();
  const usable = voices.filter((v) => allowNetwork || v.localService);
  const exact = usable.filter((v) => v.lang.replace('_', '-').toLowerCase() === tag);
  const near = usable.filter((v) => v.lang.toLowerCase().startsWith(prefix));
  const rank = (list: V[]) => list.find((v) => v.localService) ?? list[0] ?? null;
  return rank(exact) ?? rank(near);
}

type MakeUtterance = (text: string) => SpeechSynthesisUtterance;

export function createSpeaker(synth: SynthLike, makeUtterance: MakeUtterance): Speaker {
  // A speak() waiting for the voice list; cancel() drops it, so a late list never talks over a recording.
  let pending: (() => void) | null = null;
  const dropPending = () => {
    if (pending) synth.removeEventListener?.('voiceschanged', pending);
    pending = null;
  };
  return {
    speak(text, lang, allowNetwork) {
      dropPending();
      const say = (): boolean => {
        const voice = pickVoice(synth.getVoices(), lang, allowNetwork);
        if (!voice) return false;
        const utterance = makeUtterance(text);
        utterance.lang = lang;
        utterance.voice = voice as SpeechSynthesisVoice;
        synth.cancel();
        synth.speak(utterance);
        return true;
      };
      if (synth.getVoices().length > 0) return say();
      // Chrome loads the voice list late: wait for it once.
      const listener = () => {
        if (pending !== listener) return; // cancelled or replaced
        pending = null;
        synth.removeEventListener?.('voiceschanged', listener);
        say();
      };
      pending = listener;
      synth.addEventListener?.('voiceschanged', listener);
      return true;
    },
    cancel() {
      dropPending();
      synth.cancel();
    },
  };
}

/** The browser's speaker, or null without `speechSynthesis`. */
export function browserSpeaker(win: Window = window): Speaker | null {
  const w = win as Window & { speechSynthesis?: SpeechSynthesis; SpeechSynthesisUtterance?: typeof SpeechSynthesisUtterance };
  if (!w.speechSynthesis || !w.SpeechSynthesisUtterance) return null;
  const Utterance = w.SpeechSynthesisUtterance;
  return createSpeaker(w.speechSynthesis, (text) => new Utterance(text));
}
