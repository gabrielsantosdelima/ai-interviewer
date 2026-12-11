// Shapes of the web API (docs/web-api.md). JSON is camelCase, enums snake_case, timestamps ISO 8601 UTC.
// The UI renders these values as given: it never computes, rounds or adjusts a score.

export interface ProblemIssue {
  path: string;
  message: string;
}

export interface DoctorItem {
  id: string;
  ok: boolean;
  message: string;
  fix: string | null;
}

export type Language = 'en' | 'pt-BR';

export interface BudgetConfig {
  totalMinutes: number;
  feedbackReserveMinutes: number;
  minQuestions: number;
  maxQuestions: number;
  defaultSecondsPerQuestion: number;
}

export interface ScoreWeights {
  pitch: number;
  interview: number;
}

export interface VoiceConfig {
  enabled: boolean;
  speakQuestions: boolean;
  cloudSpeechConsent: boolean;
}

export interface AppConfig {
  schemaVersion: number;
  language: string;
  budget: BudgetConfig;
  scoreWeights: ScoreWeights;
  voice: VoiceConfig;
}

export interface CvMeta {
  sourceName: string;
  format: string;
  sha256: string;
  importedAt: string;
  pages: number;
  chars: number;
  words: number;
}

export interface CvView {
  meta: CvMeta;
  text: string;
}

export interface InjectionHit {
  term: string;
  snippet: string;
}

export interface CvImportResult {
  meta: CvMeta;
  hits: InjectionHit[];
  tooShort: boolean;
}

export type SessionPhase = 'pitch' | 'awaiting_jd' | 'interview' | 'done' | 'abandoned';

export interface SessionScores {
  pitch: number | null;
  interview: number | null;
  combined: number | null;
}

export interface Session {
  schemaVersion: number;
  id: string;
  label: string | null;
  createdAt: string;
  phase: SessionPhase;
  language: string;
  rubricVersion: string;
  budget: BudgetConfig;
  scoreWeights: ScoreWeights;
  injectionFlags: { source: string; term: string; snippet: string }[];
  interviewStartedAt: string | null;
  pausedAt: string | null;
  lastActivityAt: string;
  scores: SessionScores;
  completedAt: string | null;
}

export type BudgetVerdict = 'continue' | 'wrap_up' | 'stop';
export type BudgetPace = 'ok' | 'speed_up' | 'over_time';

export interface BudgetView {
  sessionId: string;
  phase: SessionPhase;
  paused: boolean;
  elapsedSeconds: number;
  totalSeconds: number;
  remainingSeconds: number;
  questionsAsked: number;
  questionsAnswered: number;
  questionsSkipped: number;
  projectedTotal: number;
  minQuestions: number;
  maxQuestions: number;
  verdict: BudgetVerdict;
  pace: BudgetPace;
  /** Plan topic ids never asked about: present only once the session is done (the plan is hidden before). */
  uncoveredTopics?: string[];
  /** Questions per kind: present only once the session is done. */
  kindCounts?: Record<string, number>;
}

/** What PUT jd / extras answer: a short text or an injection hit is a field, not an error. */
export interface DocResult {
  chars: number;
  short: boolean;
  hits: InjectionHit[];
}

export interface PlanTopic {
  id: string;
  name: string;
  source: 'jd' | 'extras' | 'cv';
  priority: number;
}

/** The hidden topic plan; readable only once the session is done. */
export interface InterviewPlan {
  schemaVersion: number;
  topics: PlanTopic[];
}

export interface ReportView {
  path: string;
  content: string;
}

export interface SessionState {
  session: Session;
  budget: BudgetView;
}

export interface HistoryRow {
  id: string;
  label: string | null;
  createdAt: string;
  phase: SessionPhase;
  pitchScore: number | null;
  interviewScore: number | null;
  combinedScore: number | null;
  questionsAsked: number;
  activeMinutes: number;
  weakestCriterion: string | null;
  minQuestions: number;
  overallDelta: number | null;
  pitchDelta: number | null;
  interviewDelta: number | null;
}

export interface TrendPoint {
  id: string;
  value: number;
}

export interface HistoryResponse {
  entries: HistoryRow[];
  trends: { overall: TrendPoint[]; pitch: TrendPoint[]; interview: TrendPoint[] };
  unreadable: string[];
}

export type TurnPhase = 'pitch' | 'interview';

/** How a spoken pitch was captured; the Core computes `edited` (the client never sends it). */
export interface TurnVoice {
  rawTranscript: string;
  audioSeconds: number;
  engine: string;
  edited: boolean;
}

export interface Turn {
  id: string;
  phase: TurnPhase;
  seq: number;
  kind: string;
  question: string;
  topic: string | null;
  difficulty: number | null;
  followUpOf: string | null;
  askedAt: string;
  answer: string | null;
  answeredAt: string | null;
  skipped: boolean;
  voice?: TurnVoice;
}

/** What the browser recognized for a spoken answer. No `edited`: an unknown property is 400. */
export interface VoiceCapture {
  rawTranscript: string;
  audioSeconds: number;
  engine: 'web-speech';
}

export interface AnswerRequest {
  text: string;
  voice?: VoiceCapture;
}

export interface AnswerResult {
  turn: Turn;
  words: number;
  seconds: number;
  budget: BudgetView;
}

export interface Evidence {
  source: 'answer' | 'cv' | 'jd' | 'extras';
  turnId: string | null;
  quote: string;
}

export interface PhaseEvaluation {
  schemaVersion: number;
  sessionId: string;
  phase: TurnPhase;
  rubricVersion: string;
  summary: string;
  criteria: { id: string; score: number; justification: string; evidence: Evidence[] }[];
  inconsistencies: { claim: string; severity: string; evidence: Evidence[]; clarifyingQuestion: string }[];
  strengths: { text: string; evidence: Evidence[] }[];
  improvements: { issue: string; fix: string; evidence: Evidence[] }[];
  perQuestion: { turnId: string; score: number; note: string; betterAnswer: string }[];
}

export interface ScoreBreakdown {
  total: number;
  criteria: { id: string; weight: number; score: number; points: number }[];
}

export interface EvaluationView {
  evaluation: PhaseEvaluation;
  score: ScoreBreakdown;
  criteria: { id: string; name: string; weight: number }[];
}

export type JobState = 'queued' | 'running' | 'succeeded' | 'failed';

/** One event of a job stream (docs/web-api.md, Jobs and events). */
export type JobEvent =
  | { id: number; event: 'status'; data: { stage: string; message: string } }
  | { id: number; event: 'plan'; data: { topicsCount: number } }
  | { id: number; event: 'question'; data: { turn: Turn; number: number; max: number } }
  | { id: number; event: 'result'; data: { phase: TurnPhase; score: number | null; combined: number | null } }
  | { id: number; event: 'error'; data: { code: string; detail: string; issues: ProblemIssue[] } };

export interface JobView {
  id: string;
  sessionId: string;
  kind: string;
  state: JobState;
  createdAt: string;
  finishedAt: string | null;
  events: JobEvent[];
}

export interface JobWatch {
  /** Every event, in order; `plan`, `question`, `result` and `error` end the job. */
  onEvent(event: JobEvent): void;
  /** The job is gone (expired or unknown) before it ended: reload the state from the session routes. */
  onLost(): void;
}
