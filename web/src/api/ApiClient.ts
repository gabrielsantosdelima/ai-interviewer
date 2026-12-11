import type {
  AppConfig,
  CvImportResult,
  CvView,
  DoctorItem,
  HistoryResponse,
  Session,
  SessionState,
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
  abandonSession(id: string): Promise<Session>;

  history(): Promise<HistoryResponse>;
}
