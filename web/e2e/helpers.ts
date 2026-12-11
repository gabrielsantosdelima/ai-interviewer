import { expect, type Page } from '@playwright/test';
import { fileURLToPath } from 'node:url';

export const cvFile = fileURLToPath(new URL('./fixtures/sam-carter-cv.txt', import.meta.url));

export const jobDescription = [
  'Senior Backend Engineer - Contoso Payments',
  'We run payment processing on .NET and need an engineer who owns services end to end.',
  'Must have: C#, ASP.NET Core, Kafka (consumers, partitions, offsets), PostgreSQL, Kubernetes.',
  'Nice to have: Azure, observability, domain-driven design.',
  'You will design idempotent consumers, review code and mentor two mid-level engineers.',
].join('\n');

export const typedPitch =
  'I am a backend engineer with eight years of experience in payment systems, and I led a team of five on a migration to event driven services.';

/** Imports the fixture CV on the Setup screen and waits for the result. */
export async function importCv(page: Page) {
  await page.goto('/setup');
  await page.getByLabel('CV file').setInputFiles(cvFile);
  await expect(page.getByText(/Imported/)).toContainText('sam-carter-cv.txt');
}

/** Starts an attempt from the Attempt screen; lands in the pitch room. */
export async function startAttempt(page: Page) {
  await page.goto('/');
  await page.getByRole('button', { name: 'Start an attempt' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Pitch' })).toBeVisible();
  await expect(page.getByTestId('question')).toBeVisible();
}

/** Types the pitch, submits it and waits for the pitch score. */
export async function typePitchAndScore(page: Page) {
  await page.getByRole('button', { name: 'Type instead' }).click();
  await page.getByLabel('Your answer').fill(typedPitch);
  await page.getByRole('button', { name: 'Submit answer' }).click();
  await expect(page.getByTestId('pitch-score')).toBeVisible();
}

/** Saves the job description and the extras and waits for the first question. */
export async function startInterview(page: Page, extras = 'The team runs Kafka on Kubernetes.') {
  await page.getByRole('button', { name: 'Continue to the interview' }).click();
  await page.getByLabel('Job description text').fill(jobDescription);
  await page.getByRole('button', { name: 'Save the job description' }).click();
  if (extras) {
    await page.getByLabel('Extras text').fill(extras);
    await page.getByRole('button', { name: 'Save extras and start' }).click();
  } else {
    await page.getByRole('button', { name: 'No extras' }).click();
  }
  await expect(page.getByRole('heading', { name: 'Question 1' })).toBeVisible({ timeout: 30_000 });
}
