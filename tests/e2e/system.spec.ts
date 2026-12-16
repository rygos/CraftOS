import { expect, test } from '@playwright/test';

for (const state of [
  { scenario: 'before migration', status: 503, health: 'Unhealthy', text: 'System-API erreichbar, nicht bereit.' },
  { scenario: 'after migration', status: 200, health: 'Healthy', text: 'System-API bereit.' }
]) {
  test(`shows the real API state ${state.scenario}`, async ({ page, baseURL }) => {
    const errors: string[] = [];
    page.on('pageerror', (error) => errors.push(error.message));
    const [infoResponse, readyResponse] = await Promise.all([
      page.waitForResponse(`${baseURL}/api/v1/system/info`),
      page.waitForResponse(`${baseURL}/health/ready`),
      page.goto('/')
    ]);
    await expect(page.getByRole('heading', { name: 'CraftOS', exact: true })).toBeVisible();
    await expect(page.getByText(`${state.text} Produkt CraftOS, Schnittstelle v1.`, { exact: true })).toBeVisible();
    expect(infoResponse.status()).toBe(200);
    expect(await infoResponse.json()).toStrictEqual({ product: 'CraftOS', apiVersion: 'v1' });
    expect(readyResponse.status()).toBe(state.status);
    expect(await readyResponse.text()).toBe(state.health);
    expect(errors).toEqual([]);
  });
}
