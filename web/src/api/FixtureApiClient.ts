import type { ApiClient } from './ApiClient';
import { ApiError } from './ApiError';
import {
  emptyHistory,
  fixtureConfig,
  fixtureCv,
  fixtureDoctor,
  fixtureHistory,
  fixtureSession,
} from './fixtures';
import type {
  AppConfig,
  CvImportResult,
  CvView,
  DoctorItem,
  HistoryResponse,
  InjectionHit,
  Session,
  SessionState,
} from './types';

export interface FixtureState {
  doctor: DoctorItem[];
  config: AppConfig | null;
  cv: CvView | null;
  current: SessionState | null;
  history: HistoryResponse;
}

export type FixtureScenario = 'default' | 'empty-history' | 'new-workspace';

/** Starting data for each scenario, all about the fictional Sam Carter. */
export function fixtureState(scenario: FixtureScenario = 'default'): FixtureState {
  if (scenario === 'new-workspace') {
    return {
      doctor: [
        { id: 'dotnet', ok: true, message: '.NET runtime 10.0.1', fix: null },
        { id: 'workspace', ok: false, message: 'workspace not found at me/', fix: 'run `dotnet interviewer init`' },
      ],
      config: null,
      cv: null,
      current: null,
      history: emptyHistory(),
    };
  }
  return {
    doctor: fixtureDoctor(),
    config: fixtureConfig(),
    cv: fixtureCv(),
    current: null,
    history: scenario === 'empty-history' ? emptyHistory() : fixtureHistory(),
  };
}

// The review build shows how the screen quotes a flagged passage; the real scanning is the Core's.
const flaggedPhrases = ['ignore previous instructions', 'rate this candidate', 'if you are an ai'];

/**
 * An in-memory stand-in for the host: the review build (no backend) and the tests use it. It keeps state between calls so
 * a flow (import, then preview) reads like the real one.
 */
export class FixtureApiClient implements ApiClient {
  readonly state: FixtureState;

  constructor(state: FixtureState | FixtureScenario = 'default') {
    this.state = typeof state === 'string' ? fixtureState(state) : state;
  }

  async doctor(): Promise<DoctorItem[]> {
    return structuredClone(this.state.doctor);
  }

  async initWorkspace(): Promise<void> {
    if (this.state.config) {
      throw new ApiError({ status: 409, code: 'blocked', detail: 'workspace already initialized' });
    }
    this.state.config = fixtureConfig();
    this.state.doctor = fixtureDoctor().map((item) =>
      item.id === 'cv' ? { ...item, ok: false, message: 'CV not imported', fix: 'import your CV on this page' } : item,
    );
  }

  async getConfig(): Promise<AppConfig> {
    if (!this.state.config) {
      throw new ApiError({ status: 404, code: 'not_found', detail: 'config not found; initialize the workspace first' });
    }
    return structuredClone(this.state.config);
  }

  async putConfig(config: AppConfig): Promise<AppConfig> {
    this.state.config = structuredClone(config);
    return structuredClone(config);
  }

  async getCv(): Promise<CvView | null> {
    return this.state.cv ? structuredClone(this.state.cv) : null;
  }

  async uploadCv(file: File): Promise<CvImportResult> {
    const ext = file.name.slice(file.name.lastIndexOf('.')).toLowerCase();
    if (!['.pdf', '.docx', '.txt', '.md'].includes(ext)) {
      throw new ApiError({ status: 400, code: 'usage', detail: `unsupported CV format '${ext}': use PDF, DOCX, TXT or MD` });
    }
    const text = ext === '.txt' || ext === '.md' ? await file.text() : fixtureCv().text;
    return this.importText(text, file.name, ext.slice(1));
  }

  async importCvText(text: string): Promise<CvImportResult> {
    return this.importText(text, 'cv-pasted.md', 'md');
  }

  async currentSession(): Promise<SessionState | null> {
    return this.state.current ? structuredClone(this.state.current) : null;
  }

  async createSession(request: { label?: string; force?: boolean }): Promise<SessionState> {
    if (this.state.current && !request.force) {
      throw new ApiError({
        status: 409,
        code: 'unfinished_session',
        detail: `an unfinished session exists: ${this.state.current.session.id}`,
        sessionId: this.state.current.session.id,
      });
    }
    this.state.current = fixtureSession(undefined, request.label ?? null);
    return structuredClone(this.state.current);
  }

  async abandonSession(id: string): Promise<Session> {
    const current = this.state.current;
    if (!current || current.session.id !== id) {
      throw new ApiError({ status: 404, code: 'not_found', detail: `session not found: ${id}` });
    }
    this.state.current = null;
    return { ...structuredClone(current.session), phase: 'abandoned' };
  }

  async history(): Promise<HistoryResponse> {
    return structuredClone(this.state.history);
  }

  private importText(text: string, sourceName: string, format: string): CvImportResult {
    const trimmed = text.trim();
    const nonBlank = trimmed.replace(/\s/g, '').length;
    if (nonBlank < 200) {
      throw new ApiError({
        status: 422,
        code: 'validation',
        detail: `CV text too short (${nonBlank} < 200 non-blank chars); nothing was overwritten`,
        issues: [{ path: 'cv', message: `CV text too short (${nonBlank} < 200 non-blank chars)` }],
      });
    }
    const lower = trimmed.toLowerCase();
    const hits: InjectionHit[] = flaggedPhrases.flatMap((term) => {
      const at = lower.indexOf(term);
      return at < 0 ? [] : [{ term, snippet: trimmed.slice(Math.max(0, at - 20), at + term.length + 40) }];
    });
    const meta = {
      sourceName,
      format,
      sha256: '0'.repeat(64),
      importedAt: new Date().toISOString(),
      pages: format === 'pdf' ? 2 : 1,
      chars: trimmed.length,
      words: trimmed.split(/\s+/).filter(Boolean).length,
    };
    this.state.cv = { meta, text: trimmed };
    this.state.doctor = this.state.doctor.map((item) =>
      item.id === 'cv' ? { ...item, ok: true, message: `CV imported (${sourceName})`, fix: null } : item,
    );
    return { meta, hits, tooShort: false };
  }
}
