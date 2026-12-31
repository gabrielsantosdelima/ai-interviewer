import { expect, test } from '@playwright/test';
import { installSpeech } from './fakeSpeech';
import { importCv, startAttempt, typedPitch } from './helpers';

test.beforeEach(async ({ request }) => {
  expect((await request.get('/__e2e/reset')).ok()).toBe(true);
});

// The attempt screen's setup check may still be on its way when a test ends.
test.afterEach(({ page }) => page.unrouteAll({ behavior: 'ignoreErrors' }));

test('a refused microphone offers Try again and Type instead, and typing works', async ({ page }) => {
  await installSpeech(page, 'not-allowed');
  await importCv(page);
  await startAttempt(page);

  await page.getByRole('button', { name: 'Start recording' }).click();
  await page.getByRole('button', { name: 'Allow and record' }).click();
  await expect(page.getByRole('alert')).toContainText('The browser blocked the microphone');
  await expect(page.getByRole('button', { name: 'Try again' })).toBeVisible();

  await page.getByRole('button', { name: 'Type instead' }).click();
  await page.getByLabel('Your answer').fill(typedPitch);
  await page.getByRole('button', { name: 'Submit answer' }).click();
  await expect(page.getByRole('heading', { name: 'Pitch score' })).toBeVisible();
  await expect(page.getByTestId('pitch-score')).toBeVisible();
});

test('a browser without speech recognition shows the text mode only', async ({ page }) => {
  await installSpeech(page, 'absent');
  await importCv(page);
  await startAttempt(page);

  await expect(page.getByText('Voice answers need Chrome or Edge')).toBeVisible();
  await expect(page.getByRole('button', { name: 'Start recording' })).toHaveCount(0);
  await expect(page.getByRole('button', { name: 'Record instead' })).toHaveCount(0);

  await page.getByLabel('Your answer').fill(typedPitch);
  await page.getByRole('button', { name: 'Submit answer' }).click();
  await expect(page.getByRole('heading', { name: 'Pitch score' })).toBeVisible();
});
