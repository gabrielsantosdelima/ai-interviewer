import { defineConfig, devices } from '@playwright/test';

// The browser tests run against tests/Interviewer.Web.E2EHost: the real host with a scripted interviewer and evaluator,
// serving the production build (run `npm run build` first). Chromium only; no real microphone (see e2e/fakeSpeech.ts).
const port = 5081;

export default defineConfig({
  testDir: './e2e',
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [['list'], ['html', { open: 'never' }]] : [['list']],
  use: {
    baseURL: `http://127.0.0.1:${port}`,
    trace: 'retain-on-failure',
  },
  projects: [{ name: 'chromium', use: { ...devices['Desktop Chrome'] } }],
  webServer: {
    command: `dotnet run --project ../tests/Interviewer.Web.E2EHost -c Release -- --port ${port}`,
    url: `http://127.0.0.1:${port}/api/health`,
    reuseExistingServer: !process.env.CI,
    timeout: 180_000,
    stdout: 'pipe',
  },
});
