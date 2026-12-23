// Appended to the exact private capture helper in the disposable QA runner.
import { chromium as galleryChromium, expect as galleryExpect } from '@playwright/test';

async function labGallery() {
  const values=JSON.parse(galleryRead(0,'utf8'));
  const {address,access,reviewer,day}=values;
  const url=new URL(address);
  if(!/^http:\/\/127\.0\.0\.1:[0-9]{4,5}$/.test(url.origin)||url.pathname!='/mandanten'||
      !/^[a-f0-9]{64}$/.test(access)||! /^[a-f0-9]{64}$/.test(reviewer)||!/^\d{4}-\d{2}-\d{2}$/.test(day)) return;
  const session={origin:url.origin,known:[access,reviewer]};
  const browser=await galleryChromium.launch();
  async function view(slug:string, tenant:string, destination:string, action:(page:GalleryPage)=>Promise<void>) {
    const page=await browser.newPage({viewport:{width:1440,height:980}});
    page.setDefaultTimeout(5000);
    page.setDefaultNavigationTimeout(8000);
    try {
      const button=(name:string)=>page.getByRole('button',{name,exact:true});
      await page.goto(address);
      await page.getByLabel('Lokaler Zugang').fill(access);
      await button('Verbinden').click();
      await galleryExpect(page.locator('#my-tenants')).toBeVisible();
      await button(tenant).click();
      await galleryExpect(page.getByRole('combobox',{name:'Aktiver Mandant'})).toBeVisible();
      if(await button('Menü öffnen').isVisible())await button('Menü öffnen').click();
      await button(destination).click();
      await action(page);
      await captureGallery(page,slug,session);
    } catch { console.log('gallery '+slug+' lab-landmark-not-confirmed'); }
    finally { await page.context().close(); }
  }
  try {
    for(const [number,slug,count] of [['AU-207','51-labor-projektzeiten-au207',2],['AU-208','52-labor-projektzeiten-au208',1]] as const) {
      await view(slug,'Elbwerk · Einkauf und Lager','Projekte & Aufträge',async page=>{
        await page.getByRole('button',{name:'Akte öffnen für PR-52',exact:true}).click();
        await page.getByRole('combobox',{name:'Projektbereich'}).selectOption('values');
        const select=page.getByRole('combobox',{name:'Vergleich für'});
        const option=select.getByRole('option',{name:new RegExp('^Zeiten · '+number+' · ')});
        await select.selectOption((await option.getAttribute('value'))!);
        const table=page.getByRole('table',{name:'Projektzeiten · '+number});
        await galleryExpect(table.getByRole('rowheader')).toHaveCount(count);
        await galleryExpect(table.getByText('Offen · 1 ungeprüft',{exact:true})).toHaveCount(count);
      });
    }
    await view('53-labor-dienstabdeckung','Nordhafen · Einsatzplanung','Ressourcen',async page=>{
      await page.getByLabel('Datum',{exact:true}).fill(day);
      await page.getByLabel('Beginn in Berlin',{exact:true}).fill('10:00');
      await page.getByLabel('Dauer in Minuten',{exact:true}).fill('60');
      await page.getByRole('button',{name:'Anzeigen',exact:true}).click();
      const coverage=page.getByRole('region',{name:'Dienstabdeckung'});
      await galleryExpect(coverage).toContainText('Lückenlos');
      await galleryExpect(coverage).toContainText('10:30');
      await galleryExpect(coverage).toContainText(/10:20.*10:40/);
    });
    await view('55-labor-lager','Elbwerk · Einkauf und Lager','Lager',async page=>{
      const main=page.getByRole('main');
      await galleryExpect(main).toContainText('Mantelleitung');
      const article=main.getByRole('button',{name:/Mantelleitung/});
      if(await article.count()===1)await article.click();
      await galleryExpect(main).toContainText(/25(?:[,.]0+)?\s*M\b/i);
    });
    await view('56-labor-lieferungen','Elbwerk · Einkauf und Lager','Bestellungen',async page=>{
      const main=page.getByRole('main');
      await galleryExpect(main).toContainText('Förde Kabeltechnik');
      await galleryExpect(main.getByRole('button',{name:/Wareneingang · Pos\./})).toHaveCount(2);
    });
  } finally {await browser.close();}
}
void labGallery().catch(()=>process.exitCode=1);
