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
