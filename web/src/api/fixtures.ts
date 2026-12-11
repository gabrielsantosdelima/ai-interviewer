// Fictional data for the review build and the tests. Sam Carter is not a real person; never put real data here.
import type { AppConfig, CvView, DoctorItem, EvaluationView, HistoryResponse, SessionState, Turn } from './types';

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

export const fixturePitchQuestion =
  'Tell me about yourself, your experience and the projects you have worked on, briefly.';

/** Sam Carter's spoken pitch as the fake recognizer delivers it (three final results). */
export const fixturePitchFinals = [
  'I am a backend engineer with six years on dotnet services for logistics and payments',
  'at Northwind Freight I split the order API into four services behind a gateway',
  'and I led the move to dotnet 8 for eleven services',
];

export function fixturePitchTurn(answered = false): Turn {
  return {
    id: 'p1',
    phase: 'pitch',
    seq: 1,
    kind: 'pitch',
    question: fixturePitchQuestion,
    topic: null,
    difficulty: null,
    followUpOf: null,
    askedAt: '2026-12-10T10:00:05.000Z',
    answer: answered ? fixturePitchFinals.join(' ') : null,
    answeredAt: answered ? '2026-12-10T10:02:10.000Z' : null,
    skipped: false,
  };
}

/** A stored pitch evaluation of Sam Carter's pitch; the total and points are what the Core would print. */
export function fixturePitchEvaluation(id = '20261210-1000-e5'): EvaluationView {
  const answer = (quote: string) => ({ source: 'answer' as const, turnId: 'p1', quote });
  return {
    evaluation: {
      schemaVersion: 1,
      sessionId: id,
      phase: 'pitch',
      rubricVersion: '1',
      summary: 'A clear backend profile with two concrete projects; impact is stated without numbers.',
      criteria: [
        { id: 'structure', score: 7, justification: 'Role, then two projects in order.', evidence: [answer('I am a backend engineer')] },
        { id: 'concision', score: 8, justification: 'Three sentences, no filler.', evidence: [answer('six years on dotnet services')] },
        { id: 'seniority', score: 6, justification: 'Ownership is implied, not shown.', evidence: [answer('I led the move to dotnet 8')] },
        { id: 'confidence', score: 7, justification: 'Direct statements.', evidence: [answer('I split the order API')] },
        { id: 'coverage', score: 6, justification: 'Payments work is named but not described.', evidence: [answer('logistics and payments')] },
        { id: 'impact', score: 4, justification: 'No result is measured.', evidence: [answer('four services behind a gateway')] },
        { id: 'cv_consistency', score: 8, justification: 'Matches the CV.', evidence: [answer('eleven services')] },
      ],
      inconsistencies: [
        {
          claim: 'The pitch says the order API became four services; the CV dates that work from 2022, while the pitch gives no year.',
          severity: 'low',
          evidence: [
            answer('I split the order API into four services'),
            { source: 'cv', turnId: null, quote: 'Split a monolithic order API into four ASP.NET Core services behind a gateway.' },
          ],
          clarifyingQuestion: 'When did the split happen, and which part of it did you own?',
        },
      ],
      strengths: [{ text: 'Names real systems.', evidence: [answer('Northwind Freight')] }],
      improvements: [
        {
          issue: 'No measured result for the service split.',
          fix: 'Add one number: deploy time, incidents or latency before and after.',
          evidence: [answer('I split the order API into four services behind a gateway')],
        },
        {
          issue: 'The payments experience is only a word.',
          fix: 'Give one sentence on the refund flow and its idempotent handlers.',
          evidence: [answer('logistics and payments')],
        },
        {
          issue: 'Leadership is a verb with no scope.',
          fix: 'Say how many people and how long the .NET 8 move took.',
          evidence: [answer('I led the move to dotnet 8 for eleven services')],
        },
      ],
      perQuestion: [],
    },
    score: {
      total: 65,
      criteria: [
        { id: 'structure', weight: 10, score: 7, points: 7 },
        { id: 'concision', weight: 10, score: 8, points: 8 },
        { id: 'seniority', weight: 20, score: 6, points: 12 },
        { id: 'confidence', weight: 15, score: 7, points: 10.5 },
        { id: 'coverage', weight: 15, score: 6, points: 9 },
        { id: 'impact', weight: 15, score: 4, points: 6 },
        { id: 'cv_consistency', weight: 15, score: 8, points: 12 },
      ],
    },
    criteria: [
      { id: 'structure', name: 'Structure and clarity', weight: 10 },
      { id: 'concision', name: 'Concision', weight: 10 },
      { id: 'seniority', name: 'Seniority signals', weight: 20 },
      { id: 'confidence', name: 'Posture and confidence', weight: 15 },
      { id: 'coverage', name: 'Topic coverage', weight: 15 },
      { id: 'impact', name: 'Evidence of impact', weight: 15 },
      { id: 'cv_consistency', name: 'Consistency with the CV', weight: 15 },
    ],
  };
}
