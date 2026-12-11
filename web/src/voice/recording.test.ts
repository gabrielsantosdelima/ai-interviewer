import { FakeSpeechRecognizer } from './FakeSpeechRecognizer';
import { Recorder, type RecorderState } from './recording';

function setup() {
  const fakes: FakeSpeechRecognizer[] = [];
  const states: RecorderState[] = [];
  const recorder = new Recorder(
    () => {
      const fake = new FakeSpeechRecognizer();
      fakes.push(fake);
      return fake;
    },
    (s) => states.push(s),
  );
  const last = () => states[states.length - 1]!;
  return { recorder, fakes, last, fake: () => fakes[fakes.length - 1]! };
}

beforeEach(() => {
  vi.useFakeTimers();
  vi.setSystemTime(new Date('2026-12-10T10:00:00Z'));
});

afterEach(() => {
  vi.useRealTimers();
});

describe('Recorder', () => {
  it('shows the finals and the current interim separately while listening', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('I am a backend engineer');
    fake().emitInterim('with six');
    expect(last()).toMatchObject({ kind: 'listening', finals: 'I am a backend engineer', interim: 'with six' });
  });

  it('restarts after a spontaneous onend and concatenates the finals with one space', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('first part ');
    fake().emitEnd(); // the browser stopped by itself (silence)
    expect(fake().starts).toBe(2);
    expect(fake().running).toBe(true);
    fake().emitFinal(' second part');
    vi.advanceTimersByTime(10_000);
    recorder.stop();
    fake().emitEnd();
    expect(last()).toMatchObject({ kind: 'review', raw: 'first part second part', seconds: 10, notice: null });
  });

  it('Stop waits for the last final before the review', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('one');
    vi.advanceTimersByTime(5000);
    recorder.stop();
    expect(fake().stops).toBe(1);
    expect(last()).toMatchObject({ kind: 'listening', stopping: true });
    vi.advanceTimersByTime(800);
    fake().emitFinal('two');
    fake().emitEnd();
    expect(last()).toMatchObject({ kind: 'review', raw: 'one two', seconds: 5 });
  });

  it('Stop gives up waiting after 2 s', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('only this');
    vi.advanceTimersByTime(4000);
    recorder.stop();
    vi.advanceTimersByTime(1999);
    expect(last().kind).toBe('listening');
    vi.advanceTimersByTime(1);
    expect(last()).toMatchObject({ kind: 'review', raw: 'only this', seconds: 4 });
    expect(fake().aborts).toBe(1);
  });

  it('warns at 4:30 and stops at 5:00 with 300 seconds', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('a long pitch');
    vi.advanceTimersByTime(269_000);
    expect(last()).toMatchObject({ kind: 'listening', warning: false });
    vi.advanceTimersByTime(1_000);
    expect(last()).toMatchObject({ kind: 'listening', warning: true });
    vi.advanceTimersByTime(30_000);
    expect(fake().stops).toBe(1);
    fake().emitEnd();
    expect(last()).toMatchObject({ kind: 'review', raw: 'a long pitch', seconds: 300, notice: 'limit' });
  });

  it('discards a recording under 3 s', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('hi');
    vi.advanceTimersByTime(2900);
    recorder.stop();
    fake().emitEnd();
    expect(last()).toEqual({ kind: 'idle', tooShort: true });
  });

  it('opens the review with a warning when nothing was recognized', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitError('no-speech');
    fake().emitEnd(); // silence: restarted
    expect(fake().starts).toBe(2);
    vi.advanceTimersByTime(6000);
    recorder.stop();
    fake().emitEnd();
    expect(last()).toMatchObject({ kind: 'review', raw: '', notice: 'no-speech' });
  });

  it.each([
    ['not-allowed', 'mic-blocked'],
    ['service-not-allowed', 'mic-blocked'],
    ['audio-capture', 'no-mic'],
  ])('%s becomes the %s error and keeps the captured text', (code, error) => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('already said');
    fake().emitError(code);
    expect(last()).toEqual({ kind: 'error', error, captured: 'already said' });
    fake().emitEnd();
    expect(fake().starts).toBe(1); // no restart after an error
  });

  it.each([
    ['network', 'network'],
    ['aborted', 'interrupted'],
  ])('%s stops and opens the review with the text so far', (code, notice) => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('kept text');
    vi.advanceTimersByTime(1500);
    fake().emitError(code);
    expect(last()).toMatchObject({ kind: 'review', raw: 'kept text', seconds: 2, notice });
  });

  it('ignores aborted while stopping', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('text');
    vi.advanceTimersByTime(4000);
    recorder.stop();
    fake().emitError('aborted');
    fake().emitEnd();
    expect(last()).toMatchObject({ kind: 'review', raw: 'text', notice: null });
  });

  it('keeps a pending interim as a final when the browser ends by itself', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('first');
    fake().emitInterim('half said');
    fake().emitEnd();
    expect(fake().starts).toBe(2);
    expect(last()).toMatchObject({ kind: 'listening', finals: 'first half said', interim: '' });
    fake().emitFinal('then more');
    vi.advanceTimersByTime(5000);
    recorder.stop();
    fake().emitEnd();
    expect(last()).toMatchObject({ kind: 'review', raw: 'first half said then more' });
  });

  it('keeps a pending interim when Stop times out', () => {
    const { recorder, fake, last } = setup();
    recorder.start();
    fake().emitFinal('settled');
    fake().emitInterim('still a guess');
    vi.advanceTimersByTime(4000);
    recorder.stop();
    vi.advanceTimersByTime(2000);
    expect(last()).toMatchObject({ kind: 'review', raw: 'settled still a guess', seconds: 4 });
  });
});
