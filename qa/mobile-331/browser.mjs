import { chromium } from '../../tests/e2e/node_modules/playwright/index.mjs';
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import assert from 'node:assert/strict';

const [engine, name, url, log] = process.argv.slice(2);
const cmd = (...args) => execFileSync(engine, args, { encoding: 'utf8' });
const adb = (...args) => cmd('exec', name, 'adb', '-s', 'emulator-5554', ...args);
const password = fs.readFileSync(log, 'utf8').match(/One-time local VNC password: (\S+)/)?.[1];
assert(password && password.length === 8);
assert.equal(cmd('inspect','--format','{{.HostConfig.NetworkMode}}',name).trim(), 'none');
const dump = () => {
  adb('shell','uiautomator','dump','/sdcard/window.xml');
  return adb('shell','cat','/sdcard/window.xml');
};
const browser = await chromium.launch({ headless: true });
try {
  const page = await browser.newPage({ viewport: { width: 1100, height: 1500 } });
  await page.goto(url);
  const input = page.locator('#noVNC_password_input');
  await input.waitFor({ timeout: 30000 });
  await input.fill('wrong123');
  await page.locator('#noVNC_credentials_button').click();
  await page.waitForFunction(() => document.querySelector('#noVNC_status')?.classList.contains('noVNC_status_error'), undefined, { timeout: 30000 });
  await page.reload();
  await input.waitFor({ timeout: 30000 });
  try {
    await input.fill(password);
  } catch {
    throw new Error('VNC password input unavailable');
  }
  await page.locator('#noVNC_credentials_button').click();
  const canvas = page.locator('#noVNC_container canvas');
  await canvas.waitFor({ timeout: 30000 });
  await page.waitForFunction(() => {
    const c = document.querySelector('#noVNC_container canvas');
    return c && c.width === 1024 && c.height === 1440;
  });
  assert.match(dump(), /Systemstatus/);
  const baseline = await canvas.screenshot();
  // Exercise actual browser input rather than using adb to tap. Flutter accepts
  // hardware keyboard focus traversal; the status/measurement screen is offline.
  await canvas.click({ position: { x: 500, y: 700 } });
  for (let i=0; i<8; i++) {
    await page.keyboard.press('Tab');
    await page.keyboard.press('Enter');
    await page.waitForTimeout(500);
    if (dump().includes('Rechteck ausmessen')) break;
  }
  assert.match(dump(), /Rechteck ausmessen/);
  const changed = await canvas.screenshot();
  assert.notDeepEqual(baseline, changed);
  console.log('Wrong VNC password rejected; authenticated browser VNC session and actual input reached manual measurement screen.');
} finally {
  await browser.close();
}
