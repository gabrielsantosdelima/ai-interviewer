/**
 * The unsent answer of one turn, kept in `sessionStorage` (spec 8: backend down, tab reloaded): the text on screen and,
 * for a recording, what the browser recognized. Cleared once the Core recorded the answer.
 */
export interface AnswerDraft {
  mode: 'voice' | 'typed';
  text: string;
  raw?: string;
  seconds?: number;
}

const key = (sessionId: string, turnId: string) => `ai-interviewer.draft.${sessionId}.${turnId}`;

export function loadDraft(sessionId: string, turnId: string): AnswerDraft | null {
  try {
    const value = sessionStorage.getItem(key(sessionId, turnId));
    if (!value) return null;
    const parsed = JSON.parse(value) as AnswerDraft;
    return parsed && typeof parsed.text === 'string' ? parsed : null;
  } catch {
    return null;
  }
}

export function saveDraft(sessionId: string, turnId: string, draft: AnswerDraft): void {
  try {
    sessionStorage.setItem(key(sessionId, turnId), JSON.stringify(draft));
  } catch {
    // storage full or disabled: the text stays on screen
  }
}

export function clearDraft(sessionId: string, turnId: string): void {
  try {
    sessionStorage.removeItem(key(sessionId, turnId));
  } catch {
    // ignore
  }
}
