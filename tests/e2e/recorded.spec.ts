import AxeBuilder from '@axe-core/playwright';
import { expect, test } from '@playwright/test';

// The build without a server: npm run build:recorded, then npm run preview:recorded, in src/ghostbus-ui.
const address = process.env.RECORDED_ADDRESS;
test.skip(!address, 'Set RECORDED_ADDRESS to test the build without a server.');
test.beforeEach(({ page }) => page.route('**/tiles.openfreemap.org/**', (route) => route.abort()));

test('the recording plays by itself, starts again, and needs no server', async ({ page }) => {
  const problems: string[] = [];
  page.on('pageerror', (error) => problems.push(error.message));
  page.on('websocket', (socket) => problems.push(`Connected to ${socket.url()}`));
  page.on('request', (request) => request.url().includes('/api/') && problems.push(`Asked for ${request.url()}`));

  await page.goto(address!);
  await expect(page.getByText('Recorded data, 23 December 2026')).toBeVisible();
  const time = page.getByRole('slider', { name: 'Time' });
  const start = Number(await time.inputValue());
  await expect.poll(async () => Number(await time.inputValue()), { timeout: 30_000 }).toBeGreaterThan(start);

  await test.step('it starts again at the end', async () => {
    await page.getByText('60×').click();
    await time.focus();
    await page.keyboard.press('End');
    await expect.poll(async () => Number(await time.inputValue()) - start, { timeout: 30_000 }).toBeLessThan(1800);
    await expect(page.getByRole('button', { name: 'Pause' })).toBeVisible();
  });

  await test.step('a route page can be refreshed', async () => {
    await page.getByRole('link', { name: 'Routes' }).click();
    await page.getByRole('row').filter({ hasText: /\d%/ }).getByRole('link').first().click();
    await page.reload();
    await expect(page.getByRole('heading', { name: 'Delay through the day' })).toBeVisible();
    expect((await new AxeBuilder({ page }).analyze()).violations.map(({ id }) => id)).toEqual([]);
  });

  expect(problems).toEqual([]);
});
