import AxeBuilder from '@axe-core/playwright';
import { expect, type Page, test } from '@playwright/test';

// The street map comes from an outside service. Without it, only the buses can change between two pictures.
test.beforeEach(({ page }) => page.route('**/tiles.openfreemap.org/**', (route) => route.abort()));

const map = (page: Page) => page.locator('.map');

/** Checks the page against the usual accessibility rules: WCAG 2.2, levels A and AA. */
async function expectAccessible(page: Page) {
  const { violations } = await new AxeBuilder({ page })
    .withTags(['wcag2a', 'wcag2aa', 'wcag21a', 'wcag21aa', 'wcag22aa'])
    .analyze();
  expect(violations.map(({ id, nodes }) => `${id}: ${nodes.map(({ target }) => target.join(' ')).join(', ')}`)).toEqual(
    [],
  );
}

test('the demo opens, buses move, and alerts and the replay work', async ({ page }) => {
  const errors: string[] = [];
  page.on('pageerror', (error) => errors.push(error.message));

  await test.step('at least 50 buses are shown', async () => {
    await page.goto('/');
    await expect(page.getByText('Recorded data, 23 December 2026')).toBeVisible({ timeout: 90_000 });
    await expect
      .poll(async () => Number.parseInt((await page.locator('.status').textContent()) ?? '', 10), { timeout: 90_000 })
      .toBeGreaterThanOrEqual(50);
  });

  await test.step('they move', async () => {
    await page.waitForTimeout(5_000); // Route lines finish loading.
    const before = await map(page).screenshot();
    await page.waitForTimeout(10_000);
    expect((await map(page).screenshot()).equals(before)).toBe(false);
  });

  await test.step('the filters change what is shown', async () => {
    await page.getByRole('button', { name: 'Only late and missing' }).click();
    await expect(page.getByText(/^Filtered: showing \d+ bus/)).toBeVisible();
    await page.getByRole('button', { name: 'Show everything' }).click();
    await expect(page.getByText(/^Filtered/)).toHaveCount(0);
  });

  await test.step('a bus stop is found and lists its next buses, using only the keyboard', async () => {
    await page.getByRole('searchbox').focus();
    await page.keyboard.type('corn exchange');
    await page.keyboard.press('Enter');
    const stops = page.getByRole('list', { name: 'Bus stops found' }).getByRole('button');
    await expect(stops.first()).toBeVisible();
    await expectAccessible(page);

    await stops.first().focus();
    await page.keyboard.press('Enter');
    await expect(page.getByRole('heading', { name: /Corn Exchange/ })).toBeFocused();
    await expect(page.getByRole('list', { name: 'Next buses' }).getByRole('listitem').first()).toBeVisible();
    await expectAccessible(page);
    await page.getByRole('button', { name: 'Clear search' }).click();
  });

  await test.step('an alert explains itself', async () => {
    const alert = page.getByRole('list', { name: 'Alerts' }).getByRole('button').first();
    await alert.click();
    await expect(alert).toHaveAttribute('aria-expanded', 'true');
    await expect(page.locator('.reason')).toBeVisible();
  });

  await test.step('the replay plays at 60 times the speed', async () => {
    await page.getByRole('link', { name: 'Replay' }).click();
    const time = page.getByRole('slider', { name: 'Time' });
    await expect(time).toBeVisible({ timeout: 90_000 });
    await expectAccessible(page);
    await page.getByText('60×').click();
    const start = Number(await time.inputValue());
    await expect.poll(async () => Number(await time.inputValue()) - start, { timeout: 30_000 }).toBeGreaterThan(180);
  });

  await test.step('a route shows its day', async () => {
    await page.getByRole('link', { name: 'Routes' }).click();
    // A route with no buses at all has no delays to show.
    await page.getByRole('row').filter({ hasText: /\d%/ }).getByRole('link').first().click();
    await expect(page.getByRole('heading', { name: 'Delay through the day' })).toBeVisible();
    await expectAccessible(page);
  });

  expect(errors).toEqual([]);
});
