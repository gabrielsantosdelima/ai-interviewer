import type { ApiClient } from './ApiClient';
import { ApiError } from './ApiError';
import {
  emptyHistory,
  fixtureConfig,
  fixtureCv,
  fixtureDoctor,
  fixtureHistory,
  fixturePitchEvaluation,
  fixturePitchQuestion,
  fixturePitchTurn,
  fixtureSession,
} from './fixtures';
import type {
  AnswerRequest,
  AnswerResult,
  AppConfig,
  CvImportResult,
  CvView,
  DoctorItem,
  EvaluationView,
  HistoryResponse,
  InjectionHit,
  JobEvent,
  JobView,
  JobWatch,
  Session,
  SessionState,
  Turn,
  TurnPhase,
} from './types';

/** How the fake evaluation job ends: a score, the Core still rejecting the draft, or no `claude` (503). */
export type EvaluateOutcome = 'ok' | 'not-converging' | 'unavailable';

export interface FixtureState {
  doctor: DoctorItem[];
  config: AppConfig | null;
  cv: CvView | null;
  current: SessionState | null;
  history: HistoryResponse;
  turns: Turn[];
  evaluations: Partial<Record<TurnPhase, EvaluationView>>;
  evaluateOutcome: EvaluateOutcome;
  /** Milliseconds between two fake job events. */
  jobStepMs: number;
}

export type FixtureScenario =
  | 'default'
  | 'empty-history'
  | 'new-workspace'
  | 'pitch'
  | 'pitch-consent'
  | 'pitch-evaluated';

/** Starting data for each scenario, all about the fictional Sam Carter. */
export function fixtureState(scenario: FixtureScenario = 'default'): FixtureState {
  const base = { turns: [], evaluations: {}, evaluateOutcome: 'ok' as const, jobStepMs: 400 };
  if (scenario === 'new-workspace') {
    return {
      ...base,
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
  const state: FixtureState = {
    ...base,
    doctor: fixtureDoctor(),
    config: fixtureConfig(),
    cv: fixtureCv(),
    current: null,
    history: scenario === 'empty-history' ? emptyHistory() : fixtureHistory(),
  };
  if (scenario === 'pitch' || scenario === 'pitch-consent' || scenario === 'pitch-evaluated') {
    state.current = fixtureSession();
    state.config!.voice.cloudSpeechConsent = scenario !== 'pitch-consent';
  }
  if (scenario === 'pitch-evaluated') {
    state.turns = [fixturePitchTurn(true)];
    state.evaluations.pitch = fixturePitchEvaluation();
    state.current!.session.phase = 'awaiting_jd';
    state.current!.budget.phase = 'awaiting_jd';
    state.current!.session.scores = { pitch: 65, interview: null, combined: null };
  }
  return state;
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
    this.state.turns = [];
    this.state.evaluations = {};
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

  async getSession(id: string): Promise<SessionState> {
    return structuredClone(this.session(id));
  }

  async pauseSession(id: string): Promise<Session> {
    const current = this.session(id);
    current.session.pausedAt = new Date().toISOString();
    current.budget.paused = true;
    return structuredClone(current.session);
  }

  async resumeSession(id: string): Promise<Session> {
    const current = this.session(id);
    current.session.pausedAt = null;
    current.budget.paused = false;
    return structuredClone(current.session);
  }

  async getTranscript(id: string, phase?: TurnPhase): Promise<Turn[]> {
    this.session(id);
    return structuredClone(this.state.turns.filter((t) => !phase || t.phase === phase));
  }

  async pitchQuestion(id: string): Promise<Turn> {
    this.session(id);
    let turn = this.state.turns.find((t) => t.id === 'p1');
    if (!turn) {
      turn = { ...fixturePitchTurn(false), question: fixturePitchQuestion, askedAt: new Date().toISOString() };
      this.state.turns.push(turn);
    }
    return structuredClone(turn);
  }

  async answerTurn(id: string, turnId: string, request: AnswerRequest): Promise<AnswerResult> {
    const current = this.session(id);
    const turn = this.state.turns.find((t) => t.id === turnId);
    if (!turn) throw new ApiError({ status: 404, code: 'not_found', detail: `turn not found: ${turnId}` });
    if (turn.answeredAt) throw new ApiError({ status: 409, code: 'blocked', detail: `turn ${turnId} is already answered` });
    const text = request.text.replace(/\r\n?/g, '\n').trim();
    if (!text) throw new ApiError({ status: 409, code: 'blocked', detail: 'empty answer: write or record the answer first' });
    turn.answer = text;
    turn.answeredAt = new Date().toISOString();
    if (request.voice) {
      const raw = request.voice.rawTranscript.trim();
      turn.voice = { ...request.voice, rawTranscript: raw, edited: raw !== text };
    }
    return {
      turn: structuredClone(turn),
      words: text.split(/\s+/).length,
      seconds: 60,
      budget: structuredClone(current.budget),
    };
  }

  async evaluate(id: string, phase: TurnPhase): Promise<{ jobId: string }> {
    this.session(id);
    if (this.state.evaluateOutcome === 'unavailable') {
      throw new ApiError({
        status: 503,
        code: 'judgment_unavailable',
        detail: 'claude was not found on PATH; install Claude Code and sign in',
      });
    }
    if (this.state.evaluations[phase]) {
      throw new ApiError({ status: 409, code: 'blocked', detail: `the ${phase} is already evaluated` });
    }
    const jobId = `job-${this.jobs.size + 1}`;
    const events: JobEvent[] = [
      { id: 1, event: 'status', data: { stage: 'evaluating', message: 'The evaluator is reading the transcript.' } },
      { id: 2, event: 'status', data: { stage: 'validating', message: 'The Core is checking every quote.' } },
    ];
    if (this.state.evaluateOutcome === 'ok') {
      events.push({ id: 3, event: 'status', data: { stage: 'reporting', message: 'Writing report.md.' } });
      events.push({ id: 4, event: 'result', data: { phase, score: 65, combined: null } });
    } else {
      events.push({ id: 3, event: 'status', data: { stage: 'retrying', message: 'The draft had issues; asking again.' } });
      events.push({
        id: 4,
        event: 'error',
        data: {
          code: 'validation',
          detail: 'the evaluation was still rejected after 2 corrections',
          issues: [{ path: 'criteria[5].evidence[0].quote', message: 'quote not found in the answer of p1' }],
        },
      });
    }
    this.jobs.set(jobId, { id: jobId, sessionId: id, kind: 'evaluate', phase, events });
    return { jobId };
  }

  async getEvaluation(id: string, phase: TurnPhase): Promise<EvaluationView | null> {
    this.session(id);
    const evaluation = this.state.evaluations[phase];
    return evaluation ? structuredClone(evaluation) : null;
  }

  async getJob(jobId: string): Promise<JobView | null> {
    const job = this.jobs.get(jobId);
    if (!job) return null;
    return {
      id: job.id,
      sessionId: job.sessionId,
      kind: job.kind,
      state: 'succeeded',
      createdAt: new Date().toISOString(),
      finishedAt: null,
      events: structuredClone(job.events),
    };
  }

  /** Plays the job's events one step apart; a `result` stores the evaluation, as the host would. */
  watchJob(jobId: string, watch: JobWatch): () => void {
    const job = this.jobs.get(jobId);
    if (!job) {
      const timer = setTimeout(() => watch.onLost(), 0);
      return () => clearTimeout(timer);
    }
    const timers = job.events.map((event, i) =>
      setTimeout(() => {
        if (event.event === 'result') this.storeEvaluation(job.sessionId, job.phase);
        watch.onEvent(structuredClone(event));
      }, (i + 1) * this.state.jobStepMs),
    );
    return () => timers.forEach(clearTimeout);
  }

  async history(): Promise<HistoryResponse> {
    return structuredClone(this.state.history);
  }

  private readonly jobs = new Map<string, { id: string; sessionId: string; kind: string; phase: TurnPhase; events: JobEvent[] }>();

  private session(id: string): SessionState {
    const current = this.state.current;
    if (!current || current.session.id !== id) {
      throw new ApiError({ status: 404, code: 'not_found', detail: `session not found: ${id}` });
    }
    return current;
  }

  private storeEvaluation(id: string, phase: TurnPhase) {
    if (phase !== 'pitch' || this.state.evaluations.pitch) return;
    this.state.evaluations.pitch = fixturePitchEvaluation(id);
    const current = this.session(id);
    current.session.phase = 'awaiting_jd';
    current.budget.phase = 'awaiting_jd';
    current.session.scores = { ...current.session.scores, pitch: 65 };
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
