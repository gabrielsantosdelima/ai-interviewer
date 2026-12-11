import type { ProblemIssue } from './types';

/** An API failure: a Problem Details response (RFC 9457) or a network failure (`code: "network"`, `status: 0`). */
export class ApiError extends Error {
  readonly status: number;
  readonly code: string;
  readonly title: string;
  readonly detail: string;
  readonly issues: ProblemIssue[];
  readonly exitCode: number | null;
  readonly sessionId: string | null;

  constructor(init: {
    status: number;
    code: string;
    title?: string;
    detail?: string;
    issues?: ProblemIssue[];
    exitCode?: number | null;
    sessionId?: string | null;
  }) {
    super(init.detail || init.title || init.code);
    this.name = 'ApiError';
    this.status = init.status;
    this.code = init.code;
    this.title = init.title ?? '';
    this.detail = init.detail ?? '';
    this.issues = init.issues ?? [];
    this.exitCode = init.exitCode ?? null;
    this.sessionId = init.sessionId ?? null;
  }
}

export function isApiError(error: unknown): error is ApiError {
  return error instanceof ApiError;
}

/** A sentence for the user: the server's detail when there is one. */
export function errorText(error: unknown): string {
  if (error instanceof ApiError) {
    if (error.code === 'network') {
      return 'The local host did not answer. Check that it is running, then try again.';
    }
    return error.detail || error.title || `Request failed (${error.status}).`;
  }
  return error instanceof Error ? error.message : 'Something went wrong.';
}
