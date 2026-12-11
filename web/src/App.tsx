import { useEffect } from 'react';
import { Route, Routes, useLocation } from 'react-router-dom';
import { AppShell } from './components/AppShell';
import { FeedbackPage } from './routes/feedback/FeedbackPage';
import { HistoryPage } from './routes/history/HistoryPage';
import { HomePage } from './routes/home/HomePage';
import { InterviewPage } from './routes/interview/InterviewPage';
import { PitchPage } from './routes/pitch/PitchPage';
import { NotFound } from './routes/Placeholder';
import { SetupPage } from './routes/setup/SetupPage';

const titles: Record<string, string> = {
  '/': 'Attempt',
  '/setup': 'Setup',
  '/history': 'History',
};

function roomTitle(pathname: string): string {
  if (pathname.endsWith('/pitch')) return 'Pitch';
  if (pathname.endsWith('/interview')) return 'Interview';
  if (pathname.endsWith('/feedback')) return 'Feedback';
  return 'Attempt';
}

/** The routes of spec §5. Needs a router and an ApiProvider above it. */
export function App() {
  const { pathname } = useLocation();

  useEffect(() => {
    document.title = `${titles[pathname] ?? roomTitle(pathname)} · ai-interviewer`;
  }, [pathname]);

  return (
    <AppShell>
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/setup" element={<SetupPage />} />
        <Route path="/history" element={<HistoryPage />} />
        <Route path="/sessions/:id/pitch" element={<PitchPage />} />
        <Route path="/sessions/:id/interview" element={<InterviewPage />} />
        <Route path="/sessions/:id/feedback" element={<FeedbackPage />} />
        <Route path="*" element={<NotFound />} />
      </Routes>
    </AppShell>
  );
}
