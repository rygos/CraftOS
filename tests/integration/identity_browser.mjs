// Developer-only browser exercise. The packaged web files come from the local
// build. All API traffic goes directly to Kestrel over independently trusted TLS.
import { createRequire } from 'node:module';
import { readFileSync } from 'node:fs';
import { createHmac } from 'node:crypto';
import { fileURLToPath } from 'node:url';
import { join } from 'node:path';

const { chromium } = createRequire(new URL('../e2e/package.json', import.meta.url))('@playwright/test');
const dist = fileURLToPath(new URL('../../apps/web/dist/', import.meta.url));

function totp(key, offset) {
  const alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567';
  const bits = [...key].map(c => alphabet.indexOf(c).toString(2).padStart(5, '0')).join('');
  const bytes = Buffer.from(bits.match(/.{8}/g).map(b => Number.parseInt(b, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(Date.now() / 30000) + offset));
  const value = createHmac('sha1', bytes).update(counter).digest();
  return String((value.readUInt32BE(value.at(-1) & 15) & 0x7fffffff) % 1000000).padStart(6, '0');
}

export async function runBrowser(exercise) {
  let stage = 'start';
  let browser;
  try {
    const options = JSON.parse(readFileSync(0, 'utf8'));
    const { origin, browserPath } = options;
    if (!/^https:\/\/127\.0\.0\.1:[1-9][0-9]{3,4}$/.test(origin)) throw Error();
    browser = await chromium.launch({ executablePath: browserPath });
    const page = await browser.newPage({ locale: 'de-DE', serviceWorkers: 'block' });
    page.setDefaultTimeout(10000);
    const routes = [];
    await page.route('**/*', route => {
      const url = new URL(route.request().url());
      if (url.origin !== origin) return route.abort();
      if (url.pathname.startsWith('/api/')) {
        routes.push(url.pathname);
        return route.continue();
      }
      const asset = url.pathname === '/mandanten' ? 'index.html' : url.pathname.slice(1);
      if (!/^(?:index\.html|craftos\.svg|assets\/[a-zA-Z0-9_-]+\.(?:js|css|woff2))$/.test(asset))
        return route.abort();
      return route.fulfill({ path: join(dist, asset) });
    });
    const field = name => page.getByLabel(name, { exact: true });
    const button = name => page.getByRole('button', { name, exact: true });
    await exercise({ options, page, routes, field, button, totp, origin, step: label => { stage = label; } });
    process.stdout.write('ok\n');
  } catch {
    // Never write browser exception details, DOM or traces containing input data.
    process.stderr.write('Browser check failed at ' + stage + '\n');
    process.exitCode = 1;
  } finally {
    await browser?.close();
  }
}
