import { expect, test, type Page } from '@playwright/test';

// The journey chart is captured at 1440 x 900 in both schemes for the README.
const shot = (page: Page, name: string) => page.screenshot({ path: `../../.github/readme/08-web-app/${name}.jpg`, type: 'jpeg', quality: 88 });

test.use({ viewport: { width: 1440, height: 900 } });

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => { if (!localStorage.getItem('careloop-theme')) localStorage.setItem('careloop-theme', 'light'); });
});

test('/journeys draws the caseload as a Sankey with a count on every band and no patient identity', async ({ page }) => {
  await page.goto('/journeys');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Patient journeys');
  await expect(page.getByText('Synthetic data')).toBeVisible();
  await expect(page.locator('.journeys-summary .value')).toHaveText('107');
  await expect(page.getByText('The largest flow is Alert raised to Urgent, 35 of 107 cases.', { exact: false })).toBeVisible();

  const nodes = page.locator('.sankey-node');
  expect(await nodes.count()).toBeGreaterThanOrEqual(6);
  await expect(nodes.first()).toHaveAttribute('aria-label', 'Hypertension, 44 patients');

  await page.locator('.sankey-link').first().hover();
  await expect(page.getByRole('tooltip')).toHaveText('34 patients: Hypertension to Alert raised');
  await expect(page.locator('.sankey-link[data-state="hot"]')).toHaveCount(1);
  await page.mouse.move(0, 0);
  await expect(page.getByRole('tooltip')).toHaveCount(0);

  await nodes.first().locator('rect').hover();
  await expect(page.locator('.sankey-link[data-state="hot"]')).toHaveCount(2);
  await nodes.first().locator('rect').click();
  await page.mouse.move(0, 0);
  await expect(page.locator('.sankey-link[data-state="hot"]')).toHaveCount(2);
  await nodes.first().locator('rect').click();
  await expect(page.locator('.sankey-link[data-state="hot"]')).toHaveCount(0);

  await expect(page.locator('table.visually-hidden tbody tr')).toHaveCount(await page.locator('.sankey-link').count());
  await expect(page.locator('main')).not.toContainText(/Wanjiru|Okafor|Hassan|SYN-/);

  await page.getByRole('button', { name: '30 days' }).click();
  await expect(page.locator('.journeys-summary .value')).toHaveText('64');
  await page.getByRole('button', { name: '90 days' }).click();
  await expect(page.locator('.journeys-summary .value')).toHaveText('107');

  await page.mouse.move(0, 0);
  await page.evaluate(() => Promise.all([document.fonts.ready, ...document.getAnimations().map((a) => a.finished)]));
  await shot(page, '05-journeys-light');
  await page.getByRole('button', { name: 'Dark mode' }).click();
  await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
  await page.mouse.move(0, 0);
  await page.waitForTimeout(300);
  await shot(page, '06-journeys-dark');
});

test('the primary navigation reaches /journeys from the worklist', async ({ page }) => {
  await page.goto('/worklist');
  await page.getByRole('link', { name: 'Patient journeys' }).click();
  await page.waitForURL('**/journeys');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Patient journeys');
});
