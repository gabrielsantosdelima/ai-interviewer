import { createSpeaker, pickVoice, type SynthLike, type VoiceLike } from './tts';

const voices: (VoiceLike & { name: string })[] = [
  { name: 'cloud-en', lang: 'en-US', localService: false },
  { name: 'local-en-gb', lang: 'en-GB', localService: true },
  { name: 'local-en', lang: 'en-US', localService: true },
  { name: 'cloud-pt', lang: 'pt-BR', localService: false },
];

describe('pickVoice', () => {
  it('prefers a local voice of the exact language', () => {
    expect(pickVoice(voices, 'en-US', true)?.name).toBe('local-en');
  });

  it('uses a network voice only with consent', () => {
    expect(pickVoice(voices, 'pt-BR', false)).toBeNull();
    expect(pickVoice(voices, 'pt-BR', true)?.name).toBe('cloud-pt');
  });

  it('falls back to a local voice of the same language family', () => {
    expect(pickVoice(voices.filter((v) => v.name !== 'local-en'), 'en-US', false)?.name).toBe('local-en-gb');
  });
});

describe('createSpeaker', () => {
  function synth(list: VoiceLike[]): SynthLike & { spoken: SpeechSynthesisUtterance[]; cancels: number } {
    const s = {
      spoken: [] as SpeechSynthesisUtterance[],
      cancels: 0,
      getVoices: () => list,
      speak: (u: SpeechSynthesisUtterance) => void s.spoken.push(u),
      cancel: () => void s.cancels++,
    };
    return s;
  }
  const make = (text: string) => ({ text }) as unknown as SpeechSynthesisUtterance;

  it('says nothing without an acceptable voice', () => {
    const s = synth([{ lang: 'en-US', localService: false }]);
    expect(createSpeaker(s, make).speak('Question', 'en-US', false)).toBe(false);
    expect(s.spoken).toHaveLength(0);
  });

  it('speaks with the chosen voice and language', () => {
    const s = synth(voices);
    expect(createSpeaker(s, make).speak('Question', 'en-US', false)).toBe(true);
    expect(s.spoken[0]).toMatchObject({ text: 'Question', lang: 'en-US', voice: { name: 'local-en' } });
  });
});
