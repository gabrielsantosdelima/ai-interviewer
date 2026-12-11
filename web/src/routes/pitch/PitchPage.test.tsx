import { act, render, screen, waitFor, within } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import type { ApiClient } from '../../api/ApiClient';
import { ApiProvider } from '../../api/ApiContext';
import { FixtureApiClient } from '../../api/FixtureApiClient';
import { fixturePitchQuestion } from '../../api/fixtures';
import { App } from '../../App';
import { FakeSpeechRecognizer } from '../../voice/FakeSpeechRecognizer';
import { voiceUnsupportedNote, speechConsentNotice } from '../../voice/support';
import type { Speaker } from '../../voice/tts';
import { VoiceProvider, type VoiceEnv } from '../../voice/VoiceContext';

const id = '20261210-1000-e5';
const route = `/sessions/${id}/pitch`;

function setup(options: { scenario?: 'pitch' | 'pitch-consent' | 'pitch-evaluated'; supported?: boolean } = {}) {
  const client = new FixtureApiClient(options.scenario ?? 'pitch');
  client.state.jobStepMs = 1;
  const fakes: FakeSpeechRecognizer[] = [];
  const speaker = { speak: vi.fn<Speaker['speak']>(() => true), cancel: vi.fn() };
  const env: VoiceEnv = {
    supported: options.supported ?? true,
    createRecognizer: vi.fn(() => {
      const fake = new FakeSpeechRecognizer();
      fakes.push(fake);
      return fake;
    }),
    speaker,
  };
  const ui = (api: ApiClient) =>
    render(
      <ApiProvider client={api}>
        <VoiceProvider env={env}>
          <MemoryRouter initialEntries={[route]}>
            <App />
          </MemoryRouter>
        </VoiceProvider>
      </ApiProvider>,
    );
  return { client, env, fakes, speaker, ui, fake: () => fakes[fakes.length - 1]! };
}

let now = Date.parse('2026-12-10T10:00:00Z');
beforeEach(() => {
  sessionStorage.clear();
  now = Date.parse('2026-12-10T10:00:00Z');
  vi.spyOn(Date, 'now').mockImplementation(() => now);
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe('Pitch room', () => {
  it('shows the recorded question, resumes the session and offers no Skip', async () => {
    const { client, ui } = setup();
    const resume = vi.spyOn(client, 'resumeSession');
    ui(client);
    expect(await screen.findByTestId('question')).toHaveTextContent(fixturePitchQuestion);
    expect(resume).toHaveBeenCalledWith(id);
    expect(client.state.turns.map((t) => t.id)).toEqual(['p1']);
    expect(screen.queryByRole('button', { name: /skip/i })).not.toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Start recording' })).toBeInTheDocument();
  });

  it('speaks the question only after it was recorded, with network voices only under consent', async () => {
    const { client, speaker, ui } = setup({ scenario: 'pitch-consent' });
    let release!: () => void;
    const gate = new Promise<void>((resolve) => (release = resolve));
    const original = client.pitchQuestion.bind(client);
    vi.spyOn(client, 'pitchQuestion').mockImplementation(async (sid) => {
      await gate;
      return original(sid);
    });
    ui(client);
    await act(async () => {
      await new Promise((r) => setTimeout(r, 20));
    });
    expect(speaker.speak).not.toHaveBeenCalled();
    release();
    await screen.findByTestId('question');
    await waitFor(() => expect(speaker.speak).toHaveBeenCalledTimes(1));
    expect(speaker.speak).toHaveBeenCalledWith(fixturePitchQuestion, 'en-US', false);
  });

  it('without the Web Speech API offers only typing, with the note', async () => {
    const { client, ui } = setup({ supported: false });
    ui(client);
    expect(await screen.findByText(voiceUnsupportedNote)).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Start recording' })).not.toBeInTheDocument();
    expect(screen.queryByRole('button', { name: 'Record instead' })).not.toBeInTheDocument();
    expect(screen.getByLabelText('Your answer')).toBeInTheDocument();
  });

  it('asks for consent first and never starts the recognizer without it', async () => {
    const { client, env, ui, fake } = setup({ scenario: 'pitch-consent' });
    const put = vi.spyOn(client, 'putConfig');
    ui(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Start recording' }));
    expect(screen.getByText(speechConsentNotice)).toBeInTheDocument();
    expect(env.createRecognizer).toHaveBeenCalledTimes(0);

    await userEvent.click(screen.getByRole('button', { name: 'Type instead' }));
    expect(screen.getByLabelText('Your answer')).toBeInTheDocument();
    expect(put).not.toHaveBeenCalled();

    await userEvent.click(screen.getByRole('button', { name: 'Record instead' }));
    await userEvent.click(screen.getByRole('button', { name: 'Start recording' }));
    expect(screen.getByText(speechConsentNotice)).toBeInTheDocument(); // asked again until accepted

    await userEvent.click(screen.getByRole('button', { name: 'Allow and record' }));
    await waitFor(() => expect(fake().starts).toBe(1));
    expect(put).toHaveBeenCalledWith(expect.objectContaining({ voice: expect.objectContaining({ cloudSpeechConsent: true }) }));
    expect(client.state.config?.voice.cloudSpeechConsent).toBe(true);
  });

  it('records with live interim text, then sends the edited text with the original rawTranscript', async () => {
    const { client, speaker, ui, fake } = setup();
    const answer = vi.spyOn(client, 'answerTurn');
    ui(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Start recording' }));
    expect(speaker.cancel).toHaveBeenCalled();

    act(() => {
      fake().emitFinal('I build payment services');
      fake().emitInterim('on dot');
    });
    expect(screen.getByTestId('live-text')).toHaveTextContent('I build payment services on dot');
    expect(screen.getByTestId('interim')).toHaveTextContent('on dot');

    act(() => {
      fake().emitFinal('on dotnet');
      now += 42_000;
    });
    await userEvent.click(screen.getByRole('button', { name: 'Stop recording' }));
    act(() => fake().emitEnd());

    const box = await screen.findByLabelText('Your answer');
    expect(box).toHaveValue('I build payment services on dotnet');
    await userEvent.clear(box);
    await userEvent.type(box, 'I build payment services on .NET');
    await userEvent.click(screen.getByRole('button', { name: 'Submit answer' }));

    await waitFor(() => expect(answer).toHaveBeenCalled());
    const request = answer.mock.calls[0]![2];
    expect(request).toEqual({
      text: 'I build payment services on .NET',
      voice: { rawTranscript: 'I build payment services on dotnet', audioSeconds: 42, engine: 'web-speech' },
    });
    expect(request.voice).not.toHaveProperty('edited');
    expect(client.state.turns[0]?.voice?.edited).toBe(true);
  });

  it('typed answers carry no voice metadata, then the evaluation shows the API score', async () => {
    const { client, ui } = setup();
    const answer = vi.spyOn(client, 'answerTurn');
    ui(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Type instead' }));
    await userEvent.type(screen.getByLabelText('Your answer'), 'Typed pitch about payments.');
    await userEvent.click(screen.getByRole('button', { name: 'Submit answer' }));

    expect(answer.mock.calls[0]![2]).toEqual({ text: 'Typed pitch about payments.' });
    expect(await screen.findByTestId('pitch-score')).toHaveTextContent('65');
    expect(screen.getByRole('row', { name: /Evidence of impact/ })).toHaveTextContent('4/10');
    expect(screen.getByRole('heading', { name: 'Top 3 fixes for the pitch' })).toBeInTheDocument();
    expect(screen.getByText(/Possibly inconsistent:/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Continue to the interview' })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Pause the attempt' })).toBeInTheDocument();
  });

  it('keeps the captured text when the microphone is blocked, and Type instead carries it', async () => {
    const { client, ui, fake } = setup();
    ui(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Start recording' }));
    act(() => {
      fake().emitFinal('half of my pitch');
      fake().emitError('not-allowed');
    });
    expect(screen.getByRole('alert')).toHaveTextContent('blocked the microphone');
    expect(screen.getByRole('button', { name: 'Try again' })).toBeInTheDocument();
    await userEvent.click(screen.getByRole('button', { name: 'Type instead' }));
    expect(screen.getByLabelText('Your answer')).toHaveValue('half of my pitch');
  });

  it('names a missing microphone', async () => {
    const { client, ui, fake } = setup();
    ui(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Start recording' }));
    act(() => fake().emitError('audio-capture'));
    expect(screen.getByRole('alert')).toHaveTextContent('No microphone found');
  });

  it('a network error goes to the review with a warning and the text so far', async () => {
    const { client, ui, fake } = setup();
    ui(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Start recording' }));
    act(() => {
      fake().emitFinal('kept words');
      now += 2000;
      fake().emitError('network');
    });
    expect(await screen.findByLabelText('Your answer')).toHaveValue('kept words');
    expect(screen.getByText(/speech service stopped answering/)).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Record again' })).toBeInTheDocument();
  });

  it('restores the unsent draft of the turn after a reload', async () => {
    const { client, ui } = setup();
    sessionStorage.setItem(`ai-interviewer.draft.${id}.p1`, JSON.stringify({ mode: 'typed', text: 'draft text' }));
    ui(client);
    expect(await screen.findByLabelText('Your answer')).toHaveValue('draft text');
  });

  it('shows the reason and the doctor fix when the evaluator is unavailable', async () => {
    const { client, ui } = setup();
    client.state.evaluateOutcome = 'unavailable';
    client.state.doctor = [
      ...client.state.doctor,
      { id: 'claude', ok: false, message: 'claude not found', fix: 'install Claude Code and run `claude` once to sign in' },
    ];
    ui(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Type instead' }));
    await userEvent.type(screen.getByLabelText('Your answer'), 'My pitch.');
    await userEvent.click(screen.getByRole('button', { name: 'Submit answer' }));
    expect(await screen.findByText(/claude was not found on PATH/)).toBeInTheDocument();
    const fixes = screen.getByRole('list', { name: 'Fixes from the workspace checks' });
    expect(within(fixes).getByText('install Claude Code and run `claude` once to sign in')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: 'Retry evaluation' })).toBeInTheDocument();
  });

  it('lists the issues when the evaluation does not converge, and Retry evaluation runs it again', async () => {
    const { client, ui } = setup();
    client.state.evaluateOutcome = 'not-converging';
    ui(client);
    await userEvent.click(await screen.findByRole('button', { name: 'Type instead' }));
    await userEvent.type(screen.getByLabelText('Your answer'), 'My pitch.');
    await userEvent.click(screen.getByRole('button', { name: 'Submit answer' }));
    expect(await screen.findByText('criteria[5].evidence[0].quote')).toBeInTheDocument();
    client.state.evaluateOutcome = 'ok';
    await userEvent.click(screen.getByRole('button', { name: 'Retry evaluation' }));
    expect(await screen.findByTestId('pitch-score')).toHaveTextContent('65');
  });

  it('rebuilds the result from the Core when the pitch is already evaluated', async () => {
    const { client, ui } = setup({ scenario: 'pitch-evaluated' });
    ui(client);
    expect(await screen.findByTestId('pitch-score')).toHaveTextContent('65');
    expect(screen.queryByRole('button', { name: 'Start recording' })).not.toBeInTheDocument();
  });
});
