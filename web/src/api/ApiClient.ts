import type {
  AnswerRequest,
  AnswerResult,
  AppConfig,
  BudgetView,
  CvImportResult,
  DocResult,
  InterviewPlan,
  ReportView,
  CvView,
  DoctorItem,
  EvaluationView,
  HistoryResponse,
  JobView,
  JobWatch,
  Session,
  SessionState,
  Turn,
  TurnPhase,
} from './types';

/** Everything the screens ask the host. Errors are thrown as {@link ApiError}. */
export interface ApiClient {
  doctor(): Promise<DoctorItem[]>;
  initWorkspace(): Promise<void>;

  getConfig(): Promise<AppConfig>;
  putConfig(config: AppConfig): Promise<AppConfig>;

  /** The imported CV, or null when none was imported (404). */
  getCv(): Promise<CvView | null>;
  uploadCv(file: File): Promise<CvImportResult>;
  importCvText(text: string): Promise<CvImportResult>;

  /** The most recent unfinished attempt, or null (204). */
  currentSession(): Promise<SessionState | null>;
  createSession(request: { label?: string; force?: boolean }): Promise<SessionState>;
  getSession(id: string): Promise<SessionState>;
  pauseSession(id: string): Promise<Session>;
  /** Restarts the clock; a gap of 5 minutes or more becomes a pause (the Core's rule). */
  resumeSession(id: string): Promise<Session>;
  abandonSession(id: string): Promise<Session>;

  getTranscript(id: string, phase?: TurnPhase): Promise<Turn[]>;
  /** Records the pitch question (idempotent: an existing `p1` is returned as it is). */
  pitchQuestion(id: string): Promise<Turn>;
  answerTurn(id: string, turnId: string, request: AnswerRequest): Promise<AnswerResult>;
  /** Skips an open interview question. */
  skipTurn(id: string, turnId: string): Promise<AnswerResult>;

  /** Saves the job description (after the pitch is evaluated, until the first interview question). */
  saveJd(id: string, text: string): Promise<DocResult>;
  /** Saves the optional extras (before the first interview question; 409 after). */
  saveExtras(id: string, text: string): Promise<DocResult>;
  /** Job: the interviewer proposes the hidden plan; its events carry only `plan {topicsCount}`. */
  planInterview(id: string): Promise<{ jobId: string }>;
  /** Job: the next question, emitted only once the Core recorded it. */
  nextQuestion(id: string): Promise<{ jobId: string }>;
  /** Skips the open question (if any) and ends the interviewer process. */
  stopInterview(id: string): Promise<BudgetView>;
  /** The topic plan, or null while it is hidden (403 until the session is done). */
  getPlan(id: string): Promise<InterviewPlan | null>;
  /** Renders and writes report.md (409 before any evaluation). */
  getReport(id: string): Promise<ReportView>;

  /** Starts the evaluation job of a phase; its progress comes from {@link watchJob}. */
  evaluate(id: string, phase: TurnPhase): Promise<{ jobId: string }>;
  /** A stored evaluation, or null when the phase is not evaluated yet (404). */
  getEvaluation(id: string, phase: TurnPhase): Promise<EvaluationView | null>;
  /** A job snapshot, or null when it is unknown or expired (404). */
  getJob(jobId: string): Promise<JobView | null>;
  /** Follows a job's events; returns the function that stops following. */
  watchJob(jobId: string, watch: JobWatch): () => void;

  history(): Promise<HistoryResponse>;
}
