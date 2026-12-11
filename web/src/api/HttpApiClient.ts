import type { ApiClient } from './ApiClient';
import { ApiError } from './ApiError';
import type {
  AnswerRequest,
  AnswerResult,
  AppConfig,
  BudgetView,
  CvImportResult,
  CvView,
  DocResult,
  DoctorItem,
  EvaluationView,
  HistoryResponse,
  InterviewPlan,
  JobEvent,
  JobView,
  JobWatch,
  ProblemIssue,
  ReportView,
  Session,
  SessionState,
  Turn,
  TurnPhase,
} from './types';

type FetchLike = typeof fetch;

/** The part of `EventSource` the client uses; tests pass a fake. */
export interface EventSourceLike {
  readonly readyState: number;
  addEventListener(type: string, listener: (event: MessageEvent<string>) => void): void;
  onerror: ((event: Event) => void) | null;
  close(): void;
}

export type EventSourceFactory = (url: string) => EventSourceLike;

const jobEventNames = ['status', 'plan', 'question', 'result', 'error'] as const;
// After these a job has nothing more to say: plan and next end with their one event, evaluate with result or error.
const terminalEvents: ReadonlySet<string> = new Set(['plan', 'question', 'result', 'error']);
const closedState = 2; // EventSource.CLOSED
const enc = encodeURIComponent;

interface RequestOptions {
  method?: string;
  json?: unknown;
  form?: FormData;
  /** Statuses that are an answer, not an error (e.g. 404 for "no CV", 204 for "no session"). */
  allow?: number[];
}

/**
 * The real client: same-origin fetch against `/api`. Every request carries `X-Interviewer: 1`, which the host requires on
 * state-changing methods (docs/web-api.md); the browser adds the `Origin` itself. Problem Details become {@link ApiError}.
 */
export class HttpApiClient implements ApiClient {
  private readonly base: string;
  private readonly fetchImpl: FetchLike;
  private readonly eventSource: EventSourceFactory;

  constructor(options: { baseUrl?: string; fetch?: FetchLike; eventSource?: EventSourceFactory } = {}) {
    this.base = (options.baseUrl ?? '').replace(/\/$/, '') + '/api';
    this.fetchImpl = options.fetch ?? ((input, init) => fetch(input, init));
    this.eventSource = options.eventSource ?? ((url) => new EventSource(url));
  }

  doctor(): Promise<DoctorItem[]> {
    return this.json('/doctor');
  }

  async initWorkspace(): Promise<void> {
    await this.request('/workspace/init', { method: 'POST' });
  }

  getConfig(): Promise<AppConfig> {
    return this.json('/config');
  }

  putConfig(config: AppConfig): Promise<AppConfig> {
    return this.json('/config', { method: 'PUT', json: config });
  }

  async getCv(): Promise<CvView | null> {
    const response = await this.request('/cv', { allow: [404] });
    return response.status === 404 ? null : ((await response.json()) as CvView);
  }

  uploadCv(file: File): Promise<CvImportResult> {
    const form = new FormData();
    form.append('file', file, file.name);
    return this.json('/cv', { method: 'POST', form });
  }

  importCvText(text: string): Promise<CvImportResult> {
    return this.json('/cv/text', { method: 'POST', json: { text } });
  }

  async currentSession(): Promise<SessionState | null> {
    const response = await this.request('/sessions/current', { allow: [204] });
    return response.status === 204 ? null : ((await response.json()) as SessionState);
  }

  createSession(request: { label?: string; force?: boolean }): Promise<SessionState> {
    const body: { label?: string; force: boolean } = { force: request.force ?? false };
    if (request.label) {
      body.label = request.label;
    }
    return this.json('/sessions', { method: 'POST', json: body });
  }

  async abandonSession(id: string): Promise<Session> {
    const result = await this.json<{ session: Session }>(`/sessions/${enc(id)}/abandon`, { method: 'POST' });
    return result.session;
  }

  getSession(id: string): Promise<SessionState> {
    return this.json(`/sessions/${enc(id)}`);
  }

  async pauseSession(id: string): Promise<Session> {
    return (await this.json<{ session: Session }>(`/sessions/${enc(id)}/pause`, { method: 'POST' })).session;
  }

  async resumeSession(id: string): Promise<Session> {
    return (await this.json<{ session: Session }>(`/sessions/${enc(id)}/resume`, { method: 'POST' })).session;
  }

  getTranscript(id: string, phase?: TurnPhase): Promise<Turn[]> {
    return this.json(`/sessions/${enc(id)}/transcript${phase ? `?phase=${phase}` : ''}`);
  }

  async pitchQuestion(id: string): Promise<Turn> {
    return (await this.json<{ turn: Turn }>(`/sessions/${enc(id)}/pitch/question`, { method: 'POST' })).turn;
  }

  answerTurn(id: string, turnId: string, request: AnswerRequest): Promise<AnswerResult> {
    // Only the fields the host accepts: text, skip and, for a spoken pitch, voice without `edited`.
    const body: { text: string; skip: false; voice?: AnswerRequest['voice'] } = { text: request.text, skip: false };
    if (request.voice) {
      body.voice = {
        rawTranscript: request.voice.rawTranscript,
        audioSeconds: request.voice.audioSeconds,
        engine: request.voice.engine,
      };
    }
    return this.json(`/sessions/${enc(id)}/turns/${enc(turnId)}/answer`, { method: 'POST', json: body });
  }

  skipTurn(id: string, turnId: string): Promise<AnswerResult> {
    return this.json(`/sessions/${enc(id)}/turns/${enc(turnId)}/answer`, { method: 'POST', json: { skip: true } });
  }

  saveJd(id: string, text: string): Promise<DocResult> {
    return this.json(`/sessions/${enc(id)}/jd`, { method: 'PUT', json: { text } });
  }

  saveExtras(id: string, text: string): Promise<DocResult> {
    return this.json(`/sessions/${enc(id)}/extras`, { method: 'PUT', json: { text } });
  }

  planInterview(id: string): Promise<{ jobId: string }> {
    return this.json(`/sessions/${enc(id)}/interview/plan`, { method: 'POST' });
  }

  nextQuestion(id: string): Promise<{ jobId: string }> {
    return this.json(`/sessions/${enc(id)}/interview/next`, { method: 'POST' });
  }

  async stopInterview(id: string): Promise<BudgetView> {
    return (await this.json<{ budget: BudgetView }>(`/sessions/${enc(id)}/interview/stop`, { method: 'POST' })).budget;
  }

  async getPlan(id: string): Promise<InterviewPlan | null> {
    const response = await this.request(`/sessions/${enc(id)}/plan`, { allow: [403] });
    return response.status === 403 ? null : ((await response.json()) as InterviewPlan);
  }

  getReport(id: string): Promise<ReportView> {
    return this.json(`/sessions/${enc(id)}/report`);
  }

  evaluate(id: string, phase: TurnPhase): Promise<{ jobId: string }> {
    return this.json(`/sessions/${enc(id)}/evaluate`, { method: 'POST', json: { phase } });
  }

  async getEvaluation(id: string, phase: TurnPhase): Promise<EvaluationView | null> {
    const response = await this.request(`/sessions/${enc(id)}/evaluation/${phase}`, { allow: [404] });
    return response.status === 404 ? null : ((await response.json()) as EvaluationView);
  }

  async getJob(jobId: string): Promise<JobView | null> {
    const response = await this.request(`/jobs/${enc(jobId)}`, { allow: [404] });
    return response.status === 404 ? null : ((await response.json()) as JobView);
  }

  /**
   * The event stream is a plain same-origin GET: `EventSource` cannot set headers, and a GET needs no `X-Interviewer`
   * (docs/web-api.md). The browser reconnects by itself with `Last-Event-ID`, so the host replays only what was
   * missed. When the stream closes for good (the job expired: 404), the snapshot decides: a finished job replays its
   * last event, an unknown one is lost and the screen reloads the Core's state.
   */
  watchJob(jobId: string, watch: JobWatch): () => void {
    let done = false;
    const source = this.eventSource(`${this.base}/jobs/${enc(jobId)}/events`);
    const stop = () => {
      done = true;
      source.close();
    };
    for (const name of jobEventNames) {
      source.addEventListener(name, (message) => {
        if (done) return;
        let data: unknown;
        try {
          data = JSON.parse(message.data);
        } catch {
          return;
        }
        if (terminalEvents.has(name)) stop();
        watch.onEvent({ id: Number(message.lastEventId) || 0, event: name, data } as JobEvent);
      });
    }
    source.onerror = () => {
      if (done || source.readyState !== closedState) return; // the browser is reconnecting
      stop();
      this.getJob(jobId).then(
        (job) => {
          const last = job?.events.filter((e) => terminalEvents.has(e.event)).at(-1);
          if (last) watch.onEvent(last);
          else watch.onLost();
        },
        () => watch.onLost(),
      );
    };
    return stop;
  }

  history(): Promise<HistoryResponse> {
    return this.json('/history');
  }

  private async json<T>(path: string, options: RequestOptions = {}): Promise<T> {
    const response = await this.request(path, options);
    return (await response.json()) as T;
  }

  private async request(path: string, options: RequestOptions): Promise<Response> {
    const headers: Record<string, string> = { 'X-Interviewer': '1', Accept: 'application/json' };
    let body: BodyInit | undefined;
    if (options.json !== undefined) {
      headers['Content-Type'] = 'application/json';
      body = JSON.stringify(options.json);
    } else if (options.form) {
      body = options.form; // the browser sets the multipart boundary
    }

    let response: Response;
    try {
      response = await this.fetchImpl(this.base + path, { method: options.method ?? 'GET', headers, body });
    } catch (cause) {
      throw new ApiError({
        status: 0,
        code: 'network',
        detail: cause instanceof Error ? cause.message : 'network error',
      });
    }

    if (response.ok || options.allow?.includes(response.status)) {
      return response;
    }
    throw await toApiError(response);
  }
}

/** Maps an error response to {@link ApiError}; a body that is not Problem Details keeps the status and a generic code. */
export async function toApiError(response: Response): Promise<ApiError> {
  let problem: Record<string, unknown> | null = null;
  try {
    const parsed: unknown = await response.json();
    if (parsed && typeof parsed === 'object') {
      problem = parsed as Record<string, unknown>;
    }
  } catch {
    problem = null;
  }

  const str = (value: unknown) => (typeof value === 'string' ? value : undefined);
  const issues = Array.isArray(problem?.issues)
    ? (problem.issues as unknown[]).flatMap((issue): ProblemIssue[] => {
        if (!issue || typeof issue !== 'object') return [];
        const i = issue as Record<string, unknown>;
        return [{ path: str(i.path) ?? '', message: str(i.message) ?? '' }];
      })
    : [];

  return new ApiError({
    status: response.status,
    code: str(problem?.code) ?? 'http_error',
    title: str(problem?.title) ?? response.statusText,
    detail: str(problem?.detail) ?? '',
    issues,
    exitCode: typeof problem?.exitCode === 'number' ? problem.exitCode : null,
    sessionId: str(problem?.sessionId) ?? null,
  });
}
