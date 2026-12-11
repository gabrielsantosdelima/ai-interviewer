import type { ApiClient } from './ApiClient';
import { ApiError } from './ApiError';
import type {
  AppConfig,
  CvImportResult,
  CvView,
  DoctorItem,
  HistoryResponse,
  ProblemIssue,
  Session,
  SessionState,
} from './types';

type FetchLike = typeof fetch;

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

  constructor(options: { baseUrl?: string; fetch?: FetchLike } = {}) {
    this.base = (options.baseUrl ?? '').replace(/\/$/, '') + '/api';
    this.fetchImpl = options.fetch ?? ((input, init) => fetch(input, init));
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
    const result = await this.json<{ session: Session }>(`/sessions/${encodeURIComponent(id)}/abandon`, { method: 'POST' });
    return result.session;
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
