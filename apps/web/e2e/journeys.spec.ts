import { expect, test, type Page } from '@playwright/test';

// The journey chart is captured at 1440 x 900 in both schemes for the README.
const shot = (page: Page, name: string) => page.screenshot({ path: `../../.github/readme/08-web-app/${name}.jpg`, type: 'jpeg', quality: 88 });

test.use({ viewport: { width: 1440, height: 900 } });

test.beforeEach(async ({ page }) => {
  await page.addInitScript(() => { if (!localStorage.getItem('careloop-theme')) localStorage.setItem('careloop-theme', 'light'); });
});

test('/journeys traces a year of the synthetic cohort, filters by clicking bars and shows no patient identity', async ({ page }) => {
  await page.goto('/journeys');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Patient journeys');
  await expect(page.getByText('Synthetic data')).toBeVisible();
  const patients = page.locator('.kpis > div').first().locator('dd');
  await expect(patients).toHaveText('960');
  await expect(page.locator('.kpis')).toContainText('1,438 cases opened');

  const nodes = page.locator('.sankey-node');
  expect(await nodes.count()).toBeGreaterThanOrEqual(20);
  await expect(page.locator('.sankey-stage')).toHaveText(['Programme', 'Care tier', 'Flag', 'Priority', 'First contact', 'Outcome']);

  // Hovering a bar traces its exact paths through every stage and explains them in the detail strip.
  const urgent = page.locator('.sankey-node', { hasText: 'Urgent' });
  await urgent.locator('rect').last().hover();
  await expect(page.locator('.journey-detail h2')).toHaveText('Urgent');
  await expect(page.locator('.journey-detail')).toContainText('Came from');
  expect(await page.locator('.sankey-overlay path').count()).toBeGreaterThan(0);
  await page.mouse.move(0, 0);
  await expect(page.locator('.sankey-overlay')).toHaveCount(0);

  // Clicking bars filters the page; a second programme widens the filter, clearing restores the whole cohort.
  await page.locator('.sankey-node', { hasText: 'Heart failure' }).locator('rect').last().click();
  await expect(page.getByRole('button', { name: 'Remove filter Heart failure' })).toBeVisible();
  await expect(page.locator('.sankey-node', { hasText: 'Hypertension' })).toHaveCount(0);
  await page.getByRole('button', { name: 'Clear filters' }).click();
  await expect(page.locator('.sankey-node', { hasText: 'Hypertension' })).toHaveCount(1);

  // Folding a stage away merges its routes rather than dropping cases.
  await page.getByRole('button', { name: 'Care tier' }).click();
  await expect(page.locator('.sankey-stage')).toHaveCount(5);
  await page.getByRole('button', { name: 'Care tier' }).click();

  await expect(page.locator('table.visually-hidden tbody tr')).toHaveCount(await page.locator('.sankey-link').count() - await page.locator('.sankey-overlay path').count());
  await expect(page.locator('.routes tbody tr')).toHaveCount(8);
  await expect(page.locator('main')).not.toContainText(/Wanjiru|Okafor|Hassan|SYN-/);

  await page.getByRole('button', { name: '30 days' }).click();
  await expect(patients).not.toHaveText('960');
  await page.getByRole('button', { name: '365 days' }).click();
  await expect(patients).toHaveText('960');

});

// The README and the v1 demo video walk through these in order: the whole year, one programme traced to its outcome,
// that programme filtered, then its urgent cases, then the dark theme.
test.describe('journey walkthrough screenshots', () => {
  test.use({ viewport: { width: 1440, height: 1180 } });

  test('captures each step of following one programme from flag to outcome', async ({ page }) => {
    const settle = async () => {
      await page.evaluate(() => Promise.all([document.fonts.ready, ...document.getAnimations().map((a) => a.finished)]));
      await page.waitForTimeout(250);
    };
    const bar = (text: string) => page.locator('.sankey-node', { hasText: text }).locator('rect').last();
    await page.goto('/journeys');
    await expect(page.locator('.kpis dd').first()).toHaveText('960');
    await page.mouse.move(0, 0);
    await settle();
    await shot(page, '05-journeys-light');

    await page.getByRole('button', { name: 'Dark mode' }).click();
    await expect(page.locator('html')).toHaveAttribute('data-theme', 'dark');
    await page.mouse.move(0, 0);
    await settle();
    await shot(page, '06-journeys-dark');

    await bar('Heart failure').hover();
    await expect(page.locator('.journey-detail h2')).toHaveText('Heart failure');
    await settle();
    await shot(page, '07-journeys-trace-heart-failure');

    await bar('Heart failure').click();
    await page.mouse.move(0, 0);
    await expect(page.getByRole('button', { name: 'Remove filter Heart failure' })).toBeVisible();
    await settle();
    await shot(page, '08-journeys-heart-failure');

    await bar('Urgent').click();
    await page.mouse.move(0, 0);
    await expect(page.getByRole('button', { name: 'Remove filter Urgent' })).toBeVisible();
    await expect(page.locator('.journey-detail h2')).toHaveText('Urgent');
    await settle();
    await shot(page, '09-journeys-heart-failure-urgent');
  });
});

test('the primary navigation reaches /journeys from the worklist', async ({ page }) => {
  await page.goto('/worklist');
  await page.getByRole('link', { name: 'Patient journeys' }).click();
  await page.waitForURL('**/journeys');
  await expect(page.getByRole('heading', { level: 1 })).toHaveText('Patient journeys');
});
