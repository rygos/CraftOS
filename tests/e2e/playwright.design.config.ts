import { fileURLToPath } from 'node:url';
import { defineConfig } from '@playwright/test';

const port = process.env.CRAFTOS_DESIGN_PORT ?? '4174';
if (!/^\d{4,5}$/.test(port) || Number(port) < 1024 || Number(port) > 65535) {
  throw new Error('CRAFTOS_DESIGN_PORT must be a non-privileged port.');
}
const origin = `http://127.0.0.1:${port}`;

export default defineConfig({
  testMatch: ['design.spec.ts', 'supplier-help.spec.ts', 'customer-contact-help.spec.ts', 'demand-warehouse-pattern-468.spec.ts'],
  forbidOnly: true,
  workers: 1,
  retries: 0,
  globalTimeout: 45_000,
  timeout: 10_000,
  expect: { timeout: 2_500 },
  outputDir: 'test-results/design',
  reporter: [['list'], ['junit', { outputFile: 'test-results/design.xml' }]],
  use: { browserName: 'chromium', baseURL: origin, trace: 'off' },
  webServer: {
    command: `node node_modules/vite/bin/vite.js preview --host 127.0.0.1 --port ${port} --strictPort`,
    cwd: fileURLToPath(new URL('../../apps/web/', import.meta.url)),
    url: origin,
    timeout: 15_000,
    reuseExistingServer: false,
    gracefulShutdown: { signal: 'SIGTERM', timeout: 2_000 }
  }
});
