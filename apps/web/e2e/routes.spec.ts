import { expect, test, type Page } from '@playwright/test';
import { RUTH } from '../src/mocks';

// Screenshots land in the README folder for section 08b. Each file name says what it proves.
const shot = (page: Page, name: string) => page.screenshot({ path: `../../.github/readme/08-web-app/${name}.jpg`, type: 'jpeg', quality: 88, fullPage: true });

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => { if (!localStorage.getItem('careloop-theme')) localStorage.setItem('careloop-theme', 'light'); });
});

test('/launch without iss and launch explains the SMART launch and offers the worklist', async ({ page }) => {
  await page.goto('/launch');
  await expect(page.getByRole('alert')).toContainText('opens from inside Epic');
  await expect(page.getByText('Synthetic data')).toBeVisible();
  await shot(page, '01-launch-error-state');
  await page.getByRole('link', { name: 'Go to the worklist' }).focus();
  await expect(page.getByRole('link', { name: 'Go to the worklist' })).toBeFocused();
});

test('/launch with iss and launch asks the backend for the authorize URL and follows it', async ({ page }) => {
  await page.goto(`/launch?iss=${encodeURIComponent('https://fhir.epic.com/interconnect-fhir-oauth/api/FHIR/R4')}&launch=xyz&patientId=${RUTH}`);
  await page.waitForURL(`**/patients/${RUTH}`);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Ruth Wanjiru');
});

test('/launch without a launch token makes the clinician choose an Epic test patient before the standalone sign-in', async ({ page }) => {
  await page.goto(`/launch?iss=${encodeURIComponent('https://fhir.epic.com/interconnect-fhir-oauth/api/FHIR/R4')}&patientId=${RUTH}`);
  await expect(page.getByRole('heading', { name: 'Sign in to Epic' })).toBeVisible();
  await expect(page.getByRole('link', { name: /Sign in with Epic/ })).toHaveCount(0);
  await page.getByRole('radio', { name: /Linda Ross/ }).check();
  const href = new URL((await page.getByRole('link', { name: 'Sign in with Epic and link Linda Ross' }).getAttribute('href'))!);
  expect(href.searchParams.get('epicPatient')).toBe('eIXesllypH3M9tAA5WdJftQ3');
  expect(href.searchParams.has('launch')).toBe(false);
});

test('/smart/callback forwards code and state and lands on the patient', async ({ page }) => {
  await page.goto(`/smart/callback?code=abc&state=${RUTH}`);
  await page.waitForURL(`**/patients/${RUTH}`);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Ruth Wanjiru');
  await expect(page).not.toHaveURL(/code=|access_token|Wanjiru/);
});

test('/patients/:id shows the between-visit picture, the open case, medicines and a stale Epic chart', async ({ page }) => {
  await page.goto(`/patients/${RUTH}`);
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Ruth Wanjiru');
  await expect(page.getByText('1 open alert')).toBeVisible();
  await expect(page.getByText('Weight threshold breached')).toBeVisible();
  await expect(page.getByText('73.8', { exact: false }).first()).toBeVisible();
  await expect(page.getByText('Urgent')).toBeVisible();
  await expect(page.getByText('High risk')).toBeVisible();
  await expect(page.getByRole('status')).toContainText('Epic has not been read');
  await expect(page.getByText('Synthetic data')).toBeVisible();
  await page.getByRole('heading', { level: 1 }).waitFor();
  await page.evaluate(() => document.fonts.ready);
  await shot(page, '02-patient-view-light');
});

test('/patients/:id in dark mode, toggled and persisted', async ({ page }) => {
  await page.goto(`/patients/${RUTH}`);
  await page.getByRole('button', { name: 'Dark mode' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  await page.reload();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Ruth Wanjiru');
  await page.evaluate(() => document.fonts.ready);
  await shot(page, '03-patient-view-dark');
});

test('/worklist lists live cases most urgent first and links to each patient', async ({ page }) => {
  await page.goto('/worklist');
  const priorities = page.locator('table.worklist tbody td:first-child');
  await expect(priorities).toHaveText(['Urgent', 'High', 'Low']);
  await expect(page.locator('table.worklist tbody')).not.toContainText('Wanjiru');
  await page.evaluate(() => document.fonts.ready);
  await shot(page, '04-worklist');
  await page.keyboard.press('Tab');
  await page.getByRole('link', { name: 'Open patient' }).first().click();
  await page.waitForURL(`**/patients/${RUTH}`);
});

test('/patients/:id records a blood pressure review as an openEHR composition', async ({ page }) => {
  await page.goto(`/patients/${RUTH}`);
  const review = page.locator('section', { has: page.getByRole('heading', { name: 'Chronic care review' }) });
  await expect(review.getByText('No reviews recorded yet.')).toBeVisible();
  await review.getByLabel('Systolic').fill('138');
  await review.getByLabel('Diastolic').fill('86');
  await review.getByRole('button', { name: 'Save review' }).click();
  await expect(review.getByText('Saved to the openEHR record')).toBeVisible();
  await expect(review.getByRole('list', { name: 'Recorded reviews' })).toContainText('138/86');
  await page.evaluate(() => document.fonts.ready);
  await shot(page, '07-chronic-care-review');
});
