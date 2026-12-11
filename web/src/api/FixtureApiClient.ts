import type { ApiClient } from './ApiClient';
import { ApiError } from './ApiError';
import {
  emptyHistory,
  fixtureConfig,
  fixtureCv,
  fixtureDoctor,
  fixtureHistory,
  fixtureInterviewEvaluation,
  fixtureInterviewQuestions,
  fixtureInterviewTurns,
  fixturePitchEvaluation,
  fixturePitchQuestion,
  fixturePitchTurn,
  fixturePlan,
  fixtureReport,
  fixtureSession,
} from './fixtures';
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
  InjectionHit,
  InterviewPlan,
  JobEvent,
  JobView,
  JobWatch,
  ReportView,
  Session,
  SessionState,
  Turn,
  TurnPhase,
} from './types';

/** How the fake evaluation job ends: a score, the Core still rejecting the draft, or no `claude` (503). */
export type EvaluateOutcome = 'ok' | 'not-converging' | 'unavailable';

/** How the fake plan and next-question jobs end: recorded, the proposal still invalid after 2 corrections, or 503. */
export type InterviewOutcome = 'ok' | 'invalid' | 'unavailable';

export interface FixtureState {
  doctor: DoctorItem[];
  config: AppConfig | null;
  cv: CvView | null;
  current: SessionState | null;
  history: HistoryResponse;
  turns: Turn[];
  evaluations: Partial<Record<TurnPhase, EvaluationView>>;
  evaluateOutcome: EvaluateOutcome;
  interviewOutcome: InterviewOutcome;
  plan: InterviewPlan | null;
  /** The budget says stop once this many interview questions are closed. */
  stopAfter: number;
  /** Milliseconds between two fake job events. */
  jobStepMs: number;
}

export type FixtureScenario =
  | 'default'
  | 'empty-history'
  | 'new-workspace'
  | 'pitch'
  | 'pitch-consent'
  | 'pitch-evaluated'
  | 'interview'
  | 'interview-ended'
  | 'feedback';


/** Starting data for each scenario, all about the fictional Sam Carter. */
export function fixtureState(scenario: FixtureScenario = 'default'): FixtureState {
  const base = {
    turns: [],
    evaluations: {},
    evaluateOutcome: 'ok' as const,
    interviewOutcome: 'ok' as const,
    plan: null,
    stopAfter: fixtureInterviewQuestions.length,
    jobStepMs: 400,
  };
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
  if (scenario === 'default' || scenario === 'empty-history') return state;

  state.current = fixtureSession();
  state.config!.voice.cloudSpeechConsent = scenario !== 'pitch-consent';
  if (scenario === 'pitch' || scenario === 'pitch-consent') return state;

  // From here on the pitch is evaluated: the session waits for the job description (or is past it).
  state.turns = [fixturePitchTurn(true)];
  state.evaluations.pitch = fixturePitchEvaluation();
  setPhase(state.current, 'awaiting_jd');
  state.current.session.scores = { pitch: 65, interview: null, combined: null };
  if (scenario === 'pitch-evaluated') return state;

  setPhase(state.current, 'interview');
  state.current.session.interviewStartedAt = '2026-12-10T10:08:00.000Z';
  state.plan = fixturePlan();
  if (scenario === 'interview') {
    state.turns.push(...fixtureInterviewTurns(3, 2)); // q3 is open
    recount(state, 780);
    return state;
  }

  state.turns.push(...fixtureInterviewTurns(5, 5)); // q4 and q5 were skipped
  recount(state, 1500);
  state.current.budget.verdict = 'stop';
  if (scenario === 'feedback') finishInterview(state);
  return state;
}

function setPhase(current: SessionState, phase: Session['phase']) {
  current.session.phase = phase;
  current.budget.phase = phase;
}

/** Recounts the budget from the turns, as the Core would; `elapsed` overrides the clock. */
function recount(state: FixtureState, elapsed?: number) {
  const budget = state.current!.budget;
  const questions = state.turns.filter((t) => t.phase === 'interview');
  const open = questions.some((t) => !t.answeredAt);
  budget.questionsAsked = questions.length;
  budget.questionsAnswered = questions.filter((t) => t.answeredAt && !t.skipped).length;
  budget.questionsSkipped = questions.filter((t) => t.skipped).length;
  if (elapsed !== undefined) budget.elapsedSeconds = elapsed;
  budget.remainingSeconds = Math.max(0, budget.totalSeconds - 180 - budget.elapsedSeconds);
  budget.pace = budget.elapsedSeconds > budget.totalSeconds - 180 ? 'over_time' : budget.questionsAsked < 4 ? 'ok' : 'speed_up';
  budget.verdict = !open && questions.length >= state.stopAfter ? 'stop' : 'continue';
}

/** What the host holds once the interview is evaluated: scores, the visible plan, the history row. */
function finishInterview(state: FixtureState) {
  const current = state.current!;
  state.evaluations.interview = fixtureInterviewEvaluation(current.session.id);
  setPhase(current, 'done');
  current.session.completedAt = '2026-12-10T10:36:00.000Z';
  current.session.scores = { pitch: 65, interview: 64, combined: 64 };
  current.budget.uncoveredTopics = ['kubernetes'];
  current.budget.kindCounts = { concept: 1, practical: 2, trap: 1, challenge: 1 };
  if (!state.history.entries.some((e) => e.id === current.session.id)) {
    state.history.entries.push({
      id: current.session.id,
      label: current.session.label,
      createdAt: current.session.createdAt,
      phase: 'done',
      pitchScore: 65,
      interviewScore: 64,
      combinedScore: 64,
      questionsAsked: current.budget.questionsAsked,
      activeMinutes: 25,
      weakestCriterion: 'trap_handling',
      minQuestions: current.budget.minQuestions,
      overallDelta: -3,
      pitchDelta: -6,
      interviewDelta: -2,
    });
  }
}

// The review build shows how the screen quotes a flagged passage; the real scanning is the Core's.
const flaggedPhrases = ['ignore previous instructions', 'rate this candidate', 'if you are an ai'];

function findHits(text: string): InjectionHit[] {
  const lower = text.toLowerCase();
  return flaggedPhrases.flatMap((term) => {
    const at = lower.indexOf(term);
    return at < 0 ? [] : [{ term, snippet: text.slice(Math.max(0, at - 20), at + term.length + 40) }];
  });
}

interface FixtureJob {
  id: string;
  sessionId: string;
  kind: string;
  events: JobEvent[];
  /** Runs just before the last event is delivered: what the host records when the job succeeds. */
  effect?: () => void;
}

const unavailable = () =>
  new ApiError({
    status: 503,
    code: 'judgment_unavailable',
    detail: 'claude was not found on PATH; install Claude Code and sign in',
  });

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
    const current = this.state.current;
    return current && current.session.phase !== 'done' ? structuredClone(current) : null;
  }

  async createSession(request: { label?: string; force?: boolean }): Promise<SessionState> {
    const current = this.state.current;
    if (current && current.session.phase !== 'done' && !request.force) {
      throw new ApiError({
        status: 409,
        code: 'unfinished_session',
        detail: `an unfinished session exists: ${current.session.id}`,
        sessionId: current.session.id,
      });
    }
    this.state.current = fixtureSession(undefined, request.label ?? null);
    this.state.turns = [];
    this.state.evaluations = {};
    this.state.plan = null;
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
    const text = request.text.replace(/\r\n?/g, '\n').trim();
    if (!text) throw new ApiError({ status: 409, code: 'blocked', detail: 'empty answer: write or record the answer first' });
    return this.close(id, turnId, (turn) => {
      turn.answer = text;
      if (request.voice) {
        const raw = request.voice.rawTranscript.trim();
        turn.voice = { ...request.voice, rawTranscript: raw, edited: raw !== text };
      }
    });
  }

  async skipTurn(id: string, turnId: string): Promise<AnswerResult> {
    if (turnId === 'p1') throw new ApiError({ status: 409, code: 'blocked', detail: 'the pitch cannot be skipped' });
    return this.close(id, turnId, (turn) => {
      turn.skipped = true;
    });
  }

  async saveJd(id: string, text: string): Promise<DocResult> {
    const current = this.session(id);
    const phase = current.session.phase;
    if (phase !== 'awaiting_jd' && !(phase === 'interview' && !this.hasQuestions())) {
      throw new ApiError({ status: 409, code: 'blocked', detail: `cannot set the job description in phase ${phase}` });
    }
    setPhase(current, 'interview');
    return this.doc(text);
  }

  async saveExtras(id: string, text: string): Promise<DocResult> {
    this.session(id);
    if (this.hasQuestions()) {
      throw new ApiError({ status: 409, code: 'blocked', detail: 'extras are accepted only before the first interview question' });
    }
    return this.doc(text);
  }

  async planInterview(id: string): Promise<{ jobId: string }> {
    const current = this.session(id);
    if (current.session.phase !== 'interview' || this.hasQuestions()) {
      throw new ApiError({ status: 409, code: 'blocked', detail: 'the plan needs phase interview and no question asked' });
    }
    if (this.state.interviewOutcome === 'unavailable') throw unavailable();
    const plan = fixturePlan();
    const events: JobEvent[] = [{ id: 1, event: 'status', data: { stage: 'planning', message: 'Reading the CV and the job description.' } }];
    if (this.state.interviewOutcome === 'invalid') return this.startJob(id, 'plan', [...events, this.invalidEvent(2, 'topics[0].source')]);
    events.push({ id: 2, event: 'plan', data: { topicsCount: plan.topics.length } });
    return this.startJob(id, 'plan', events, () => {
      this.state.plan = plan;
      current.session.interviewStartedAt ??= new Date().toISOString();
    });
  }

  async nextQuestion(id: string): Promise<{ jobId: string }> {
    const current = this.session(id);
    const questions = this.state.turns.filter((t) => t.phase === 'interview');
    const open = questions.find((t) => !t.answeredAt);
    if (open) throw new ApiError({ status: 409, code: 'blocked', detail: `answer or skip ${open.id} first` });
    if (!this.state.plan) throw new ApiError({ status: 409, code: 'blocked', detail: 'no interview plan yet' });
    if (current.budget.verdict === 'stop') {
      throw new ApiError({ status: 409, code: 'blocked', detail: 'interview complete: the budget says stop; go to the evaluation' });
    }
    if (this.state.interviewOutcome === 'unavailable') throw unavailable();
    const events: JobEvent[] = [{ id: 1, event: 'status', data: { stage: 'thinking', message: 'The interviewer is choosing the next question.' } }];
    if (this.state.interviewOutcome === 'invalid') return this.startJob(id, 'question', [...events, this.invalidEvent(2, 'topic')]);

    const n = questions.length;
    const source = fixtureInterviewQuestions[n % fixtureInterviewQuestions.length]!;
    const turn: Turn = {
      id: `q${n + 1}`,
      phase: 'interview',
      seq: this.state.turns.length + 1,
      kind: source.kind,
      question: source.question,
      topic: source.topic,
      difficulty: source.difficulty,
      followUpOf: null,
      askedAt: new Date().toISOString(),
      answer: null,
      answeredAt: null,
      skipped: false,
    };
    events.push({ id: 2, event: 'question', data: { turn, number: n + 1, max: current.budget.maxQuestions } });
    return this.startJob(id, 'question', events, () => {
      this.state.turns.push(structuredClone(turn));
      recount(this.state);
    });
  }

  async stopInterview(id: string): Promise<BudgetView> {
    const current = this.session(id);
    const open = this.state.turns.find((t) => t.phase === 'interview' && !t.answeredAt);
    if (open) {
      open.skipped = true;
      open.answeredAt = new Date().toISOString();
    }
    recount(this.state);
    return structuredClone(current.budget);
  }

  async getPlan(id: string): Promise<InterviewPlan | null> {
    const current = this.session(id);
    return current.session.phase === 'done' && this.state.plan ? structuredClone(this.state.plan) : null;
  }

  async getReport(id: string): Promise<ReportView> {
    this.session(id);
    if (!this.state.evaluations.pitch && !this.state.evaluations.interview) {
      throw new ApiError({ status: 409, code: 'blocked', detail: 'no evaluation yet' });
    }
    return fixtureReport(id);
  }

  async evaluate(id: string, phase: TurnPhase): Promise<{ jobId: string }> {
    this.session(id);
    if (this.state.evaluateOutcome === 'unavailable') throw unavailable();
    if (this.state.evaluations[phase]) {
      throw new ApiError({ status: 409, code: 'blocked', detail: `the ${phase} is already evaluated` });
    }
    if (this.state.turns.some((t) => t.phase === phase && !t.answeredAt)) {
      throw new ApiError({ status: 409, code: 'blocked', detail: 'answer or skip the open question first' });
    }
    const events: JobEvent[] = [
      { id: 1, event: 'status', data: { stage: 'evaluating', message: 'The evaluator is reading the transcript.' } },
      { id: 2, event: 'status', data: { stage: 'validating', message: 'The Core is checking every quote.' } },
    ];
    if (this.state.evaluateOutcome === 'ok') {
      const interview = phase === 'interview';
      events.push({ id: 3, event: 'status', data: { stage: 'reporting', message: 'Writing report.md.' } });
      events.push({ id: 4, event: 'result', data: { phase, score: interview ? 64 : 65, combined: interview ? 64 : null } });
      return this.startJob(id, 'evaluate', events, () => this.storeEvaluation(id, phase));
    }
    events.push({ id: 3, event: 'status', data: { stage: 'retrying', message: 'The draft had issues; asking again.' } });
    events.push({
      id: 4,
      event: 'error',
      data: {
        code: 'validation',
        detail: 'the evaluation was still rejected after 2 corrections',
        issues: [{ path: 'criteria[5].evidence[0].quote', message: `quote not found in the answer of ${phase === 'pitch' ? 'p1' : 'q2'}` }],
      },
    });
    return this.startJob(id, 'evaluate', events);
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

  /** Plays the job's events one step apart; the last one first applies what the host would record. */
  watchJob(jobId: string, watch: JobWatch): () => void {
    const job = this.jobs.get(jobId);
    if (!job) {
      const timer = setTimeout(() => watch.onLost(), 0);
      return () => clearTimeout(timer);
    }
    const timers = job.events.map((event, i) =>
      setTimeout(() => {
        if (i === job.events.length - 1 && job.effect) {
          job.effect();
          job.effect = undefined;
        }
        watch.onEvent(structuredClone(event));
      }, (i + 1) * this.state.jobStepMs),
    );
    return () => timers.forEach(clearTimeout);
  }

  async history(): Promise<HistoryResponse> {
    return structuredClone(this.state.history);
  }

  private readonly jobs = new Map<string, FixtureJob>();

  private startJob(id: string, kind: string, events: JobEvent[], effect?: () => void): { jobId: string } {
    const jobId = `job-${this.jobs.size + 1}`;
    this.jobs.set(jobId, { id: jobId, sessionId: id, kind, events, effect });
    return { jobId };
  }

  private invalidEvent(eventId: number, path: string): JobEvent {
    return {
      id: eventId,
      event: 'error',
      data: {
        code: 'validation',
        detail: 'the interviewer proposal was still rejected after 2 corrections',
        issues: [{ path, message: 'unknown topic id' }],
      },
    };
  }

  private hasQuestions(): boolean {
    return this.state.turns.some((t) => t.phase === 'interview');
  }

  private doc(text: string): DocResult {
    const trimmed = text.trim();
    if (!trimmed) throw new ApiError({ status: 409, code: 'blocked', detail: 'empty text' });
    return { chars: trimmed.length, short: trimmed.replace(/\s/g, '').length < 300, hits: findHits(trimmed) };
  }

  private close(id: string, turnId: string, apply: (turn: Turn) => void): AnswerResult {
    const current = this.session(id);
    const turn = this.state.turns.find((t) => t.id === turnId);
    if (!turn) throw new ApiError({ status: 404, code: 'not_found', detail: `turn not found: ${turnId}` });
    if (turn.answeredAt) throw new ApiError({ status: 409, code: 'blocked', detail: `turn ${turnId} is already answered` });
    apply(turn);
    turn.answeredAt = new Date().toISOString();
    if (turn.phase === 'interview') recount(this.state, current.budget.elapsedSeconds + 150);
    return {
      turn: structuredClone(turn),
      words: turn.answer ? turn.answer.split(/\s+/).length : 0,
      seconds: 60,
      budget: structuredClone(current.budget),
    };
  }

  private session(id: string): SessionState {
    const current = this.state.current;
    if (!current || current.session.id !== id) {
      throw new ApiError({ status: 404, code: 'not_found', detail: `session not found: ${id}` });
    }
    return current;
  }

  private storeEvaluation(id: string, phase: TurnPhase) {
    if (this.state.evaluations[phase]) return;
    const current = this.session(id);
    if (phase === 'interview') {
      finishInterview(this.state);
      return;
    }
    this.state.evaluations.pitch = fixturePitchEvaluation(id);
    setPhase(current, 'awaiting_jd');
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
    return { meta, hits: findHits(trimmed), tooShort: false };
  }
}

