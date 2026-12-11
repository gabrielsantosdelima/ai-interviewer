import { useEffect } from 'react';
import { Route, Routes, useLocation } from 'react-router-dom';
import { AppShell } from './components/AppShell';
import { HistoryPage } from './routes/history/HistoryPage';
import { HomePage } from './routes/home/HomePage';
import { PitchPage } from './routes/pitch/PitchPage';
import { NotFound, RoomPlaceholder } from './routes/Placeholder';
import { SetupPage } from './routes/setup/SetupPage';

const titles: Record<string, string> = {
  '/': 'Attempt',
  '/setup': 'Setup',
  '/history': 'History',
};

/** The routes of spec §5. The rooms of later phases are placeholders. Needs a router and an ApiProvider above it. */
export function App() {
  const { pathname } = useLocation();

  useEffect(() => {
    document.title = `${titles[pathname] ?? (pathname.endsWith('/pitch') ? 'Pitch' : 'Attempt')} · ai-interviewer`;
  }, [pathname]);

  return (
    <AppShell>
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/setup" element={<SetupPage />} />
        <Route path="/history" element={<HistoryPage />} />
        <Route path="/sessions/:id/pitch" element={<PitchPage />} />
        <Route path="/sessions/:id/interview" element={<RoomPlaceholder title="Interview room" />} />
        <Route path="/sessions/:id/feedback" element={<RoomPlaceholder title="Feedback" />} />
        <Route path="*" element={<NotFound />} />
      </Routes>
    </AppShell>
  );
}
