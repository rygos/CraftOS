import { defineConfig } from '@playwright/test';

function loopbackPort(name: string) {
  const value = process.env[name] ?? '';
  if (!/^\d{4,5}$/.test(value) || Number(value) < 1024 || Number(value) > 65535) {
    throw new Error(`${name} must be a non-privileged port. Start tests via host_smoke.py --browser.`);
  }
  return Number(value);
}

const webPort = loopbackPort('CRAFTOS_E2E_WEB_PORT');
const webOrigin = `http://127.0.0.1:${webPort}`;
const phase = process.env.CRAFTOS_E2E_PHASE;
if (phase !== 'before' && phase !== 'after' && phase !== 'providers') throw new Error('Expected migration phase: before or after.');

export default defineConfig({
  testMatch: '**/*.spec.ts',
  grep: new RegExp(`${phase} migration$`),
  forbidOnly: true,
  workers: 1,
  retries: 0,
  globalTimeout: phase === 'after' ? 240_000 : 60_000,
  outputDir: `test-results/runs/${phase}`,
  reporter: [['list'], ['junit', { outputFile: `test-results/browser-${phase}.xml` }]],
  use: { browserName: 'chromium', baseURL: webOrigin, trace: 'off' }
});
