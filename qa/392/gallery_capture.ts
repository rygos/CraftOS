import type { Page as GalleryPage } from '@playwright/test';
import { mkdirSync as galleryMkdir, readFileSync as galleryRead, writeFileSync as galleryWrite } from 'node:fs';
import { isAbsolute as galleryAbsolute, join as galleryJoin } from 'node:path';

const source = '5ce5cb2ff586e75357b412c5e4cdea5e35e03f12';

type GallerySession = {origin:string;known:string[]};
async function safeView(page: GalleryPage, session?:GallerySession): Promise<boolean> {
  const url = new URL(page.url());
  const origin=session?.origin ?? ('http://127.0.0.1:' + process.env.CRAFTOS_E2E_WEB_PORT);
  if (!/^http:\/\/127\.0\.0\.1:[0-9]{4,5}$/.test(origin) || url.origin !== origin ||
      url.username || url.password || url.search || url.hash) return false;
  const accounts = process.env.CRAFTOS_E2E_ACCOUNTS;
  if (!session && (!accounts || !galleryAbsolute(accounts))) return false;
  const known = session?.known ?? ['a', 'b'].map(name => galleryRead(galleryJoin(accounts!,name),'utf8').trim());
  if (known.some(value => value.length < 20)) return false;
  return await page.evaluate((known) => {
    const body = document.body;
    if (!body || !document.querySelector('main') || !body.innerText.trim()) return false;
    const visible = (el: Element) => el.getClientRects().length > 0 &&
      getComputedStyle(el).visibility !== 'hidden' && getComputedStyle(el).display !== 'none';
    const credentials = /(?:Passwort|Einmalcode|Aktivierungscode|Wiederherstellungscode|Lokaler Zugang|API[ -]?Token|Zugangsschl(?:ü|ue)ssel|Geheimnis|Ersatzcode|Sicherheitscode|Anmeldecode)/i;
    const values: string[] = [body.innerText];
    for (const node of document.querySelectorAll<HTMLInputElement|HTMLTextAreaElement>('input, textarea')) {
      if (!visible(node)) continue;
      const label = Array.from(node.labels ?? []).map(item => item.innerText).join(' ');
      const meta = [label,node.getAttribute('aria-label'),node.getAttribute('placeholder'), node.name,node.id].join(' ');
      if (node.type === 'password' || credentials.test(meta)) return false;
      values.push(node.value);
    }
    for (const label of document.querySelectorAll('label,legend,dt')) {
      if (visible(label) && /^(?:Passwort|Lokaler Zugang|Einmalcode|Aktivierungscode|Wiederherstellungscode|API[ -]?Token|Zugangsschl(?:ü|ue)ssel|Geheimnis|Ersatzcode|Anmeldecode|TOTP|Sicherheitscode)$/i.test((label.textContent??'').trim())) return false;
    }
    // Never capture an authentication, activation, authenticator or secret-display surface.
    const authHeading = /^(?:Testkonto verbinden|Anmelden|Anmeldung|Konto aktivieren|Aktivierung für\b.*|Passwort ändern|Passwort zurücksetzen|Sicherheitsschlüssel|Passkey(?: verwalten| einrichten)?|Authenticator(?: einrichten)?|Zwei-Faktor-Authentifizierung|TOTP|Wiederherstellungscodes|QR-Code)$/i;
    if (Array.from(document.querySelectorAll('h1,h2,h3,h4,[role=heading]')).some(node=>visible(node)&&authHeading.test((node.textContent??'').trim()))) return false;
    const authAction=/^(?:Testkonto verbinden|Verbinden|Anmelden|Einloggen|Konto aktivieren|Aktivieren und anmelden|Passwort zurücksetzen|Passkey anmelden|Authenticator einrichten)$/i;
    if(Array.from(document.querySelectorAll('button,[role=button]')).some(node=>visible(node)&&authAction.test((node.textContent??'').trim()))) return false;
    if (Array.from(document.querySelectorAll('img,svg,canvas')).some(node => visible(node) &&
      /(?:QR[- ]?Code|Passkey|Geheimnis|Anmeldecode)/i.test([node.getAttribute('alt'),node.getAttribute('aria-label'),node.getAttribute('title')].join(' ')))) return false;
    const content = values.join('\n');
    return !known.some(value => content.includes(value)) &&
      !/\b(?:ss|at|ac|rc|api|dev|pat|act)_[A-Za-z0-9_-]{16,}|Bearer [A-Za-z0-9_-]{16,}|-----BEGIN (?:RSA |EC )?PRIVATE KEY-----/i.test(content);
  }, known);
}

export async function captureGallery(page: GalleryPage, slug: string, session?: GallerySession): Promise<void> {
  const dir = process.env.CRAFTOS_GALLERY_DIR;
  if (!dir || !galleryAbsolute(dir) || process.env.CRAFTOS_GALLERY_SOURCE !== source ||
      !/^\d{2}-[a-z0-9-]+$/.test(slug)) throw new Error('Invalid private gallery configuration');
  galleryMkdir(dir,{recursive:true,mode:0o700});
  let status: 'captured'|'withheld'|'capture-failed' = 'capture-failed';
  try {
    if (!await safeView(page,session)) {status='withheld';return;}
    await page.evaluate(async () => { await document.fonts.ready; });
    const data=await page.screenshot({fullPage:false,caret:'hide',animations:'allow',scale:'css',timeout:8000});
    if (!await safeView(page,session)) {status='withheld';return;}
    if(data.length < 1000 || data.length > 8*1024*1024) return;
    galleryWrite(galleryJoin(dir,slug+'.png'),data,{flag:'wx',mode:0o600});
    status='captured';
  } catch {
    // No raw exception, screenshot, page content, auth or state in logs.
  } finally {
    galleryWrite(galleryJoin(dir,slug+'.status'),status+'\n',{flag:'wx',mode:0o600});
    console.log('gallery '+slug+' '+status);
  }
}
