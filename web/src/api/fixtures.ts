// Fictional data for the review build and the tests. Sam Carter is not a real person; never put real data here.
import type { AppConfig, CvView, DoctorItem, HistoryResponse, SessionState } from './types';

export const fixtureCvText = `Sam Carter
Backend engineer, Lisbon (remote)

Summary
Backend engineer with six years on .NET services for logistics and payments. Comfortable owning a service from the schema to the on-call rota.

Experience
Northwind Freight (fictional), Senior Software Engineer, 2022 to now
- Split a monolithic order API into four ASP.NET Core services behind a gateway.
- Moved nightly batch jobs to an outbox pattern on PostgreSQL; failed runs dropped from weekly to rare.
- Led the move from .NET 6 to .NET 8 for eleven services.

Contoso Payments (fictional), Software Engineer, 2019 to 2022
- Built the refund flow on Azure Service Bus with idempotent handlers.
- Wrote the load tests that sized the card authorization cluster.

Skills
C#, ASP.NET Core, EF Core, PostgreSQL, Redis, Azure Service Bus, Docker, Kubernetes, OpenTelemetry, xUnit

Education
BSc Computer Science, 2018
`;

export function fixtureDoctor(): DoctorItem[] {
  return [
    { id: 'dotnet', ok: true, message: '.NET runtime 10.0.1', fix: null },
    { id: 'workspace', ok: true, message: 'workspace at me/', fix: null },
    { id: 'config', ok: true, message: 'config.json valid', fix: null },
    { id: 'cv', ok: true, message: 'CV imported (sam-carter-cv.pdf, 2026-11-28)', fix: null },
    { id: 'rubric', ok: true, message: 'rubric v1 embedded', fix: null },
    { id: 'sessions', ok: true, message: 'no unfinished sessions', fix: null },
  ];
}

export function fixtureConfig(): AppConfig {
  return {
    schemaVersion: 1,
    language: 'en',
    budget: { totalMinutes: 30, feedbackReserveMinutes: 3, minQuestions: 20, maxQuestions: 30, defaultSecondsPerQuestion: 50 },
    scoreWeights: { pitch: 20, interview: 80 },
    voice: { enabled: true, speakQuestions: true, cloudSpeechConsent: false },
  };
}

export function fixtureCv(): CvView {
  return {
    meta: {
      sourceName: 'sam-carter-cv.pdf',
      format: 'pdf',
      sha256: '3f6c0a1e9b2d4c7f8e5a6b1d0c9e8f7a6b5c4d3e2f1a0b9c8d7e6f5a4b3c2d1e',
      importedAt: '2026-11-28T09:14:02.120Z',
      pages: 2,
      chars: fixtureCvText.length,
      words: fixtureCvText.split(/\s+/).filter(Boolean).length,
    },
    text: fixtureCvText,
  };
}

export function fixtureHistory(): HistoryResponse {
  return {
    entries: [
      row('20261102-0915-a1', 'First try', '2026-11-02T09:15:00.000Z', 52, 47, 48, null, null, null, 18, 'depth'),
      row('20261109-1830-b2', 'Platform team JD', '2026-11-09T18:30:00.000Z', 58, 55, 56, 6, 8, 8, 21, 'tradeoffs'),
      row('20261118-0740-c3', 'Payments JD', '2026-11-18T07:40:00.000Z', 61, 63, 63, 3, 8, 7, 24, 'tradeoffs'),
      row('20261201-2005-d4', 'Payments JD, second run', '2026-12-01T20:05:00.000Z', 71, 66, 67, 10, 3, 4, 26, 'precision'),
    ],
    trends: {
      overall: [
        { id: '20261102-0915-a1', value: 48 },
        { id: '20261109-1830-b2', value: 56 },
        { id: '20261118-0740-c3', value: 63 },
        { id: '20261201-2005-d4', value: 67 },
      ],
      pitch: [
        { id: '20261102-0915-a1', value: 52 },
        { id: '20261109-1830-b2', value: 58 },
        { id: '20261118-0740-c3', value: 61 },
        { id: '20261201-2005-d4', value: 71 },
      ],
      interview: [
        { id: '20261102-0915-a1', value: 47 },
        { id: '20261109-1830-b2', value: 55 },
        { id: '20261118-0740-c3', value: 63 },
        { id: '20261201-2005-d4', value: 66 },
      ],
    },
    unreadable: [],
  };
}

export function emptyHistory(): HistoryResponse {
  return { entries: [], trends: { overall: [], pitch: [], interview: [] }, unreadable: [] };
}

export function fixtureSession(id = '20261210-1000-e5', label: string | null = 'Payments JD, third run'): SessionState {
  const config = fixtureConfig();
  return {
    session: {
      schemaVersion: 1,
      id,
      label,
      createdAt: '2026-12-10T10:00:00.000Z',
      phase: 'pitch',
      language: 'en',
      rubricVersion: '1',
      budget: config.budget,
      scoreWeights: config.scoreWeights,
      injectionFlags: [],
      interviewStartedAt: null,
      pausedAt: null,
      lastActivityAt: '2026-12-10T10:00:00.000Z',
      scores: { pitch: null, interview: null, combined: null },
      completedAt: null,
    },
    budget: {
      sessionId: id,
      phase: 'pitch',
      paused: false,
      elapsedSeconds: 0,
      totalSeconds: 1800,
      remainingSeconds: 1620,
      questionsAsked: 0,
      questionsAnswered: 0,
      questionsSkipped: 0,
      projectedTotal: 20,
      minQuestions: 20,
      maxQuestions: 30,
      verdict: 'continue',
      pace: 'ok',
    },
  };
}

function row(
  id: string,
  label: string,
  createdAt: string,
  pitchScore: number,
  interviewScore: number,
  combinedScore: number,
  pitchDelta: number | null,
  interviewDelta: number | null,
  overallDelta: number | null,
  questionsAsked: number,
  weakestCriterion: string,
) {
  return {
    id,
    label,
    createdAt,
    phase: 'done' as const,
    pitchScore,
    interviewScore,
    combinedScore,
    questionsAsked,
    activeMinutes: 31.5,
    weakestCriterion,
    minQuestions: 20,
    overallDelta,
    pitchDelta,
    interviewDelta,
  };
}
