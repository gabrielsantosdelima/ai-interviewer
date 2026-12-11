import { fakeFetch, json, problem } from '../test/renderApp';
import { ApiError } from './ApiError';
import { fixtureConfig, fixtureCv, fixtureSession } from './fixtures';
import { HttpApiClient } from './HttpApiClient';

describe('HttpApiClient', () => {
  it('sends X-Interviewer: 1 on every request, reads and writes alike', async () => {
    const config = fixtureConfig();
    const stub = fakeFetch({
      'GET /api/config': () => json(config),
      'PUT /api/config': (init) => json(JSON.parse(String(init.body))),
      'POST /api/cv/text': () => json({ meta: fixtureCv().meta, hits: [], tooShort: false }),
    });
    const client = new HttpApiClient({ fetch: stub.fetch });

    await client.getConfig();
    await client.putConfig(config);
    await client.importCvText('text');

    expect(stub.calls).toHaveLength(3);
    for (const call of stub.calls) {
      expect((call.init.headers as Record<string, string>)['X-Interviewer']).toBe('1');
    }
    const put = stub.calls[1]!;
    expect(put.method).toBe('PUT');
    expect((put.init.headers as Record<string, string>)['Content-Type']).toBe('application/json');
    expect(JSON.parse(String(put.init.body))).toEqual(config);
  });

  it('uploads the CV as multipart with the field "file" and lets the browser set the boundary', async () => {
    const stub = fakeFetch({ 'POST /api/cv': () => json({ meta: fixtureCv().meta, hits: [], tooShort: false }) });
    const client = new HttpApiClient({ fetch: stub.fetch });

    await client.uploadCv(new File(['x'], 'cv.pdf', { type: 'application/pdf' }));

    const init = stub.calls[0]!.init;
    expect(init.body).toBeInstanceOf(FormData);
    expect((init.body as FormData).get('file')).toBeInstanceOf(File);
    expect((init.headers as Record<string, string>)['Content-Type']).toBeUndefined();
    expect((init.headers as Record<string, string>)['X-Interviewer']).toBe('1');
  });

  it('maps Problem Details to ApiError with code, status, exit code and issues', async () => {
    const stub = fakeFetch({
      'PUT /api/config': () =>
        problem(422, 'validation', 'config rejected: 1 issue(s); fix them and save again', [
          { path: 'budget.totalMinutes', message: 'must be 10-120 (got 5)' },
        ]),
    });
    const client = new HttpApiClient({ fetch: stub.fetch });

    const error = await client.putConfig(fixtureConfig()).catch((e: unknown) => e);

    expect(error).toBeInstanceOf(ApiError);
    const apiError = error as ApiError;
    expect(apiError.status).toBe(422);
    expect(apiError.code).toBe('validation');
    expect(apiError.exitCode).toBe(4);
    expect(apiError.detail).toBe('config rejected: 1 issue(s); fix them and save again');
    expect(apiError.issues).toEqual([{ path: 'budget.totalMinutes', message: 'must be 10-120 (got 5)' }]);
  });

  it('keeps the session id of unfinished_session', async () => {
    const stub = fakeFetch({
      'POST /api/sessions': () => problem(409, 'unfinished_session', 'an unfinished session exists', [], { sessionId: 's-1' }),
    });
    const error = (await new HttpApiClient({ fetch: stub.fetch }).createSession({}).catch((e: unknown) => e)) as ApiError;
    expect(error.code).toBe('unfinished_session');
    expect(error.sessionId).toBe('s-1');
  });

  it('turns a body that is not Problem Details into a generic error with the status', async () => {
    const stub = fakeFetch({ 'GET /api/history': () => new Response('<html>oops</html>', { status: 502, statusText: 'Bad Gateway' }) });
    const error = (await new HttpApiClient({ fetch: stub.fetch }).history().catch((e: unknown) => e)) as ApiError;
    expect(error.status).toBe(502);
    expect(error.code).toBe('http_error');
    expect(error.issues).toEqual([]);
  });

  it('reports a network failure as code "network"', async () => {
    const client = new HttpApiClient({
      fetch: (async () => {
        throw new TypeError('Failed to fetch');
      }) as typeof fetch,
    });
    const error = (await client.doctor().catch((e: unknown) => e)) as ApiError;
    expect(error.code).toBe('network');
    expect(error.status).toBe(0);
  });

  it('reads 404 on /cv as "no CV" and 204 on /sessions/current as "no attempt"', async () => {
    const stub = fakeFetch({
      'GET /api/cv': () => problem(404, 'not_found', 'CV not imported'),
      'GET /api/sessions/current': () => new Response(null, { status: 204 }),
    });
    const client = new HttpApiClient({ fetch: stub.fetch });
    expect(await client.getCv()).toBeNull();
    expect(await client.currentSession()).toBeNull();
  });

  it('sends a label and force when starting an attempt', async () => {
    const stub = fakeFetch({ 'POST /api/sessions': () => json(fixtureSession(), 201) });
    await new HttpApiClient({ fetch: stub.fetch }).createSession({ label: 'Payments JD' });
    expect(JSON.parse(String(stub.calls[0]!.init.body))).toEqual({ label: 'Payments JD', force: false });
  });

  it('posts a spoken answer with voice metadata and never an edited flag', async () => {
    const stub = fakeFetch({ [`POST /api/sessions/s1/turns/p1/answer`]: () => json({ turn: {}, words: 3, seconds: 9, budget: {} }) });
    await new HttpApiClient({ fetch: stub.fetch }).answerTurn('s1', 'p1', {
      text: 'edited text',
      voice: { rawTranscript: 'raw text', audioSeconds: 9, engine: 'web-speech', edited: true } as never,
    });
    expect(JSON.parse(String(stub.calls[0]!.init.body))).toEqual({
      text: 'edited text',
      skip: false,
      voice: { rawTranscript: 'raw text', audioSeconds: 9, engine: 'web-speech' },
    });
    expect((stub.calls[0]!.init.headers as Record<string, string>)['X-Interviewer']).toBe('1');
  });

  it('follows a job over SSE without custom headers and stops after the result', async () => {
    const listeners = new Map<string, (e: MessageEvent<string>) => void>();
    const source = { readyState: 1, onerror: null as ((e: Event) => void) | null, close: vi.fn(), addEventListener: (t: string, l: (e: MessageEvent<string>) => void) => listeners.set(t, l) };
    const urls: string[] = [];
    const client = new HttpApiClient({ fetch: fakeFetch({}).fetch, eventSource: (url) => (urls.push(url), source) });
    const events: unknown[] = [];
    client.watchJob('job-1', { onEvent: (e) => events.push(e), onLost: vi.fn() });
    expect(urls).toEqual(['/api/jobs/job-1/events']);

    const send = (type: string, data: unknown, id: string) =>
      listeners.get(type)!(new MessageEvent(type, { data: JSON.stringify(data), lastEventId: id }));
    send('status', { stage: 'evaluating', message: 'reading' }, '1');
    send('result', { phase: 'pitch', score: 65, combined: null }, '2');
    send('status', { stage: 'late', message: 'ignored' }, '3');
    expect(events).toEqual([
      { id: 1, event: 'status', data: { stage: 'evaluating', message: 'reading' } },
      { id: 2, event: 'result', data: { phase: 'pitch', score: 65, combined: null } },
    ]);
    expect(source.close).toHaveBeenCalled();
  });

  it('reports a job that expired while the stream was closed as lost', async () => {
    const source = { readyState: 2, onerror: null as ((e: Event) => void) | null, close: vi.fn(), addEventListener: vi.fn() };
    const client = new HttpApiClient({ fetch: fakeFetch({}).fetch, eventSource: () => source });
    const onLost = vi.fn();
    client.watchJob('gone', { onEvent: vi.fn(), onLost });
    source.onerror!(new Event('error'));
    await vi.waitFor(() => expect(onLost).toHaveBeenCalled());
  });
});
