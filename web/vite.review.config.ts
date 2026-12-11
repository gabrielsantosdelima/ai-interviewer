import { resolve } from 'node:path';
import { defineConfig } from 'vite';
import react from '@vitejs/plugin-react';

// Static review build: one page per screen in web/.review/, on FixtureApiClient data, no backend. Used by the design gate
// (spec §6.2); never served by the host. `npm run build:review`.
const root = resolve(import.meta.dirname, 'review');

export default defineConfig({
  root,
  base: './',
  publicDir: resolve(import.meta.dirname, 'public'),
  plugins: [react()],
  build: {
    outDir: resolve(import.meta.dirname, '.review'),
    emptyOutDir: true,
    rollupOptions: {
      input: {
        setup: resolve(root, 'setup.html'),
        history: resolve(root, 'history.html'),
        pitch: resolve(root, 'pitch.html'),
        'pitch-consent': resolve(root, 'pitch-consent.html'),
        'pitch-review': resolve(root, 'pitch-review.html'),
        'pitch-result': resolve(root, 'pitch-result.html'),
        'interview-jd': resolve(root, 'interview-jd.html'),
        interview: resolve(root, 'interview.html'),
        feedback: resolve(root, 'feedback.html'),
      },
    },
  },
});
