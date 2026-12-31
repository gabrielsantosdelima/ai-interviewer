import { expect, test } from '@playwright/test';
import { installSpeech, spokenSentences } from './fakeSpeech';
import { importCv, startAttempt, startInterview, typePitchAndScore } from './helpers';

test.beforeEach(async ({ request }) => {
  expect((await request.get('/__e2e/reset')).ok()).toBe(true);
});

// The attempt screen's setup check may still be on its way when a test ends.
test.afterEach(({ page }) => page.unrouteAll({ behavior: 'ignoreErrors' }));

test('a whole attempt: setup, voice pitch, interview with a skipped question, feedback, history', async ({ page }) => {
  await installSpeech(page, 'script');

  // Without a CV the first screen is Setup.
  await page.goto('/');
  await expect(page).toHaveURL(/\/setup$/);

  // Setup: import the CV.
  await importCv(page);
  await expect(page.getByRole('region', { name: 'CV text preview' })).toContainText('Sam Carter');

  // Pitch by voice: consent, record, review, edit, submit.
  await startAttempt(page);
  await page.getByRole('button', { name: 'Start recording' }).click();
  await expect(page.getByRole('group', { name: 'Speech service consent' })).toBeVisible();
  await page.getByRole('button', { name: 'Allow and record' }).click();
  await expect(page.getByTestId('live-text')).toContainText(spokenSentences[0]!);
  await page.waitForTimeout(3200); // a recording under 3 seconds is discarded
  await page.getByRole('button', { name: 'Stop recording' }).click();

  const answer = page.getByLabel('Your answer');
  await expect(answer).toHaveValue(new RegExp(spokenSentences[0]!));
  const edited = `${spokenSentences[0]} at Northwind Pay. ${spokenSentences[1]}.`;
  await answer.fill(edited);
  await page.getByRole('button', { name: 'Submit answer' }).click();

  // Pitch score, as the Core computed it.
  await expect(page.getByRole('heading', { name: 'Pitch score' })).toBeVisible();
  const pitchScore = await page.getByTestId('pitch-score').innerText();
  expect(Number(pitchScore)).toBeGreaterThan(0);

  // Job description and extras, then three questions: answer, skip, answer. The budget then says stop.
  await startInterview(page);
  await expect(page.getByTestId('question')).toContainText('Kafka consumer');
  await page.getByLabel('Your answer').fill('I commit offsets after processing and make the handler idempotent with a dedup key.');
  await page.getByRole('button', { name: 'Submit answer' }).click();

  await expect(page.getByRole('heading', { name: 'Question 2' })).toBeVisible({ timeout: 30_000 });
  await expect(page.getByTestId('question')).toContainText('Kubernetes');
  await page.getByRole('button', { name: 'Skip question' }).click();

  await expect(page.getByRole('heading', { name: 'Question 3' })).toBeVisible({ timeout: 30_000 });
  await page.getByLabel('Your answer').fill('Kafka only orders records inside one partition, so I key payments by account.');
  await page.getByRole('button', { name: 'Submit answer' }).click();

  // The budget stops the interview and the feedback opens with the Core's numbers.
  await expect(page.getByRole('heading', { name: 'Attempt scores' })).toBeVisible({ timeout: 30_000 });
  const overall = Number(await page.getByTestId('overall-score').innerText());
  const interview = Number(await page.getByTestId('interview-score').innerText());
  expect(overall).toBeGreaterThan(0);
  expect(interview).toBeGreaterThan(0);
  expect(await page.getByTestId('pitch-score').innerText()).toBe(pitchScore);
  await expect(page.getByText('1 skipped')).toBeVisible();
  await expect(page.getByTestId('alerts')).toContainText('The spoken pitch was edited');

  // History lists the attempt with the same numbers.
  await page.getByRole('navigation', { name: 'Main' }).getByRole('link', { name: 'History' }).click();
  await expect(page.getByRole('heading', { level: 1, name: 'Interview practice history' })).toBeVisible();
  const row = page.getByRole('row').filter({ has: page.getByTestId(/^overall-/) });
  await expect(row).toHaveCount(1);
  await expect(row.getByTestId(/^overall-/)).toContainText(String(overall));
  await expect(row.getByTestId(/^interview-/)).toContainText(String(interview));
  await expect(row.getByTestId(/^pitch-/)).toContainText(pitchScore);
});

test('reloading in the middle of the interview resumes at the open question', async ({ page }) => {
  await installSpeech(page, 'script');
  await importCv(page);
  await startAttempt(page);
  await typePitchAndScore(page);
  await startInterview(page, '');

  const question = (await page.getByTestId('question').innerText()).trim();
  await page.getByLabel('Your answer').fill('A half written answer');
  await page.reload();

  await expect(page.getByRole('heading', { name: 'Question 1' })).toBeVisible();
  await expect(page.getByTestId('question')).toHaveText(question);
  // The unsent text of the open turn comes back from the draft.
  await expect(page.getByLabel('Your answer')).toHaveValue('A half written answer');

  // The attempt screen sends a returning user to the same room.
  await page.goto('/');
  await page.getByRole('link', { name: 'Resume the attempt' }).click();
  await expect(page.getByRole('heading', { name: 'Question 1' })).toBeVisible();
  await expect(page.getByTestId('question')).toHaveText(question);
});
