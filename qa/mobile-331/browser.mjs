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
  const screenshot = () => execFileSync(engine, ['exec', name, 'adb', '-s',
      'emulator-5554', 'exec-out', 'screencap', '-p'], { maxBuffer: 8 * 1024 * 1024 }).toString('base64');
  // Locate the actual Android framebuffer inside the VNC desktop by comparing
  // a read-only Android screenshot with sparse stable-color framebuffer points.
  // This avoids assuming host DPI, Qt window position or emulator zoom.
  const map = await page.evaluate(async reference => {
    const target = document.querySelector('#noVNC_container canvas');
    const tw = target.width, th = target.height;
    const pixels = target.getContext('2d').getImageData(0, 0, tw, th).data;
    const bitmap = await createImageBitmap(await (await fetch('data:image/png;base64,' + reference)).blob());
    const ref = document.createElement('canvas');
    ref.width = bitmap.width; ref.height = bitmap.height;
    const rw = ref.width, rh = ref.height;
    const ctx = ref.getContext('2d');
    ctx.drawImage(bitmap, 0, 0);
    const data = ctx.getImageData(0, 0, rw, rh).data;
    const color = (x, y) => Array.from(data.slice((y * rw + x) * 4, (y * rw + x) * 4 + 3));
    const dist = (a,b) => Math.abs(a[0]-b[0])+Math.abs(a[1]-b[1])+Math.abs(a[2]-b[2]);
    const background = color(Math.floor(rw*.1), Math.floor(rh*.5));
    const samples = [];
    // Choose distinctive stable regions in distributed screen cells.
    for (let gy=0; gy<12; gy++) for (let gx=0; gx<8; gx++) {
      let best = null;
      for (let y=Math.max(12, Math.floor(gy*rh/12)+5); y<Math.min(rh-12,(gy+1)*rh/12); y+=5) {
        for (let x=Math.max(10, Math.floor(gx*rw/8)+5); x<Math.min(rw-10,(gx+1)*rw/8); x+=5) {
          const c=color(x,y);
          const stable=dist(c,color(x-3,y))+dist(c,color(x+3,y))+dist(c,color(x,y-3))+dist(c,color(x,y+3));
          if (stable>60) continue;
          const weight=dist(c,background);
          if (!best || weight>best.weight) best={x,y,c,weight};
        }
      }
      if (best) samples.push(best);
    }
    const selected=samples.sort((a,b)=>b.weight-a.weight).slice(0,42);
    // Keep uniform/background points as geometric constraints as well.
    for (let gy=1; gy<10; gy+=2) for (let gx=1; gx<7; gx+=2) {
      const x=Math.floor(gx*rw/8), y=Math.floor(gy*rh/11);
      selected.push({x,y,c:color(x,y),weight:0});
    }
    const score=(left,top,width,limit=Infinity)=>{
      const scale=width/rw, height=rh*scale;
      if(left<0||top<0||left+width>tw||top+height>th)return Infinity;
      let error=0;
      for(const p of selected){
        const x=left+Math.round(p.x*scale),y=top+Math.round(p.y*scale);
        const i=(y*tw+x)*4;
        error+=Math.abs(p.c[0]-pixels[i])+Math.abs(p.c[1]-pixels[i+1])+Math.abs(p.c[2]-pixels[i+2]);
        if(error>limit)return error;
      }
      return error;
    };
    const candidates=[];
    const minWidth=Math.floor(rw*.38),maxWidth=Math.min(tw,Math.floor(th*rw/rh),Math.floor(rw*1.25));
    for(let w=minWidth;w<=maxWidth;w+=8){
      let best={error:Infinity};
      const h=rh*w/rw;
      for(let y=0;y+h<=th;y+=8)for(let x=0;x+w<=tw;x+=8){
        const error=score(x,y,w,best.error);
        if(error<best.error)best={left:x,top:y,width:w,error};
      }
      candidates.push(best);
    }
    candidates.sort((a,b)=>a.error-b.error);
    let best=candidates[0];
    for(const c of candidates.slice(0,12)){
      for(let w=c.width-8;w<=c.width+8;w+=2)for(let y=c.top-9;y<=c.top+9;y+=2)for(let x=c.left-9;x<=c.left+9;x+=2){
        const error=score(x,y,w,best.error);
        if(error<best.error)best={left:x,top:y,width:w,error};
      }
    }
    const coarse=best;
    for(let w=coarse.width-2;w<=coarse.width+2;w++)for(let y=coarse.top-2;y<=coarse.top+2;y++)for(let x=coarse.left-2;x<=coarse.left+2;x++){
      const error=score(x,y,w,best.error);
      if(error<best.error)best={left:x,top:y,width:w,error};
    }
    return {...best, referenceWidth:rw, referenceHeight:rh, canvasWidth:tw, canvasHeight:th,
      meanError:best.error/(selected.length*3)};
  }, screenshot());
  assert(map.meanError < 45 && map.width > 0, 'Could not verify Android framebuffer location');
  const box = await canvas.boundingBox();
  assert(box);
  const point = (x,y) => ({
    x:box.x+(map.left+x*map.width/map.referenceWidth)*box.width/map.canvasWidth,
    y:box.y+(map.top+y*map.width/map.referenceWidth)*box.height/map.canvasHeight,
  });
  const uiNodes = async () => page.evaluate(xml=>{
    return Array.from(new DOMParser().parseFromString(xml,'application/xml').querySelectorAll('node'))
      .map(n=>{
        const match=n.getAttribute('bounds')?.match(/\[(\d+),(\d+)\]\[(\d+),(\d+)\]/);
        if(!match)return null;
        const [l,t,r,b]=match.slice(1).map(Number);
        if(r<=l||b<=t)return null;
        return {l,t,r,b,x:(l+r)/2,y:(t+b)/2,kind:n.getAttribute('class'),
          text:(n.getAttribute('text')||'').trim().replace(',','.'),desc:n.getAttribute('content-desc')||'',
          focused:n.getAttribute('focused')==='true',enabled:n.getAttribute('enabled')==='true',checked:n.getAttribute('checked')==='true'};
      }).filter(Boolean);
  },dump());
  const edits = nodes => nodes.filter(n=>n.kind==='android.widget.EditText'&&n.enabled).sort((a,b)=>a.t-b.t);
  const scrollBounds = nodes => nodes.find(n=>n.kind==='android.widget.ScrollView');
  const drag = async (direction) => {
    const scroll=scrollBounds(await uiNodes());
    // Use the actually visible ScrollView, not the soft keyboard region.
    const top=scroll?.t??map.referenceHeight*.2, bottom=scroll?.b??map.referenceHeight*.8;
    const left=scroll?.l??0;
    const x=left+Math.min(48,(scroll?.r??map.referenceWidth)-left-2);
    const low=top+(bottom-top)*.80, high=top+(bottom-top)*.22;
    const p=point(x,direction==='down'?low:high), q=point(x,direction==='down'?high:low);
    await page.mouse.move(p.x,p.y);await page.mouse.down();
    await page.mouse.move(q.x,q.y,{steps:18});await page.mouse.up();
    await page.waitForTimeout(500);
  };
  const lookup = async (label, exact=true, kind=null) => {
    const xml=dump();
    return page.evaluate(({xml,label,exact,kind}) => {
      const nodes=Array.from(new DOMParser().parseFromString(xml,'application/xml').querySelectorAll('node'));
      const norm=s=>s.trim().replace(/[,:·]/g,' ').replace(/\s+/g,' ');
      const describe=node=>{
        const bounds=node.getAttribute('bounds')?.match(/\[(\d+),(\d+)\]\[(\d+),(\d+)\]/);
        if(!bounds)return null;
        const [l,t,r,b]=bounds.slice(1).map(Number);
        if(r<=l||b<=t)return null;
        return {l,t,r,b,x:(l+r)/2,y:(t+b)/2,enabled:node.getAttribute('enabled'),
          kind:node.getAttribute('class'), strings:['content-desc','text','hint'].map(k=>node.getAttribute(k)||'')};
      };
      const visible=nodes.map(describe).filter(Boolean);
      if(kind === 'field'){
        const semantic=visible.filter(n=>n.strings.some(s=>{
          const value=norm(s);
          return value===label||value===label+' Meter'||value.startsWith(label+' Meter ');
        }));
        const edits=visible.filter(n=>n.kind==='android.widget.EditText');
        // Flutter may expose the floating label separately from the editable
        // node. Choose the exact semantic label, then its overlapping/nearest
        // edit bounds; never match the explanatory paragraph ("Längen").
        for(const hint of semantic){
          if(hint.kind==='android.widget.EditText')return hint;
          const nearby=edits.filter(e=>e.l<=hint.x&&e.r>=hint.x&&
             Math.abs(e.y-hint.y)<Math.max(100,e.b-e.t)).
             sort((a,b)=>Math.abs(a.y-hint.y)-Math.abs(b.y-hint.y));
          return nearby[0]||hint;
        }
        // Actual API34 UIAutomator diagnosis at run 51344156157 showed
        // three enabled EditText nodes with no native label/hint. Source
        // MeasurementPage._form declares length, width, height in this
        // order. Use the actual visible ordered bounds only if the meter
        // worksheet and all three vertically distinct fields are present.
        const order=['Länge','Breite','Höhe'];
        const ordered=edits.filter(e=>e.enabled==='true').sort((a,b)=>a.t-b.t);
        const meter=visible.some(n=>n.strings.some(s=>s.includes('0,001 bis 999,999 m')));
        const worksheet=visible.some(n=>n.strings.some(s=>s==='Aufmaß'));
        if(meter&&worksheet&&order.includes(label)&&ordered.length===3&&
           ordered[0].b<=ordered[1].t&&ordered[1].b<=ordered[2].t&&
           ordered.every(e=>Math.abs(e.l-ordered[0].l)<20&&Math.abs(e.r-ordered[0].r)<20)){
          return ordered[order.indexOf(label)];
        }
        return null;
      }
      return visible.find(n=>(!kind||n.kind===kind)&&
        n.strings.some(s=>exact?s===label:s.includes(label)))||null;
    },{xml,label,exact,kind});
  };
  const clickLabel = async (label, exact=true, kind=null) => {
    let hit=await lookup(label,exact,kind);
    for(let i=0;!hit&&i<4;i++){await drag('down');hit=await lookup(label,exact,kind);}
    for(let i=0;!hit&&i<6;i++){await drag('up');hit=await lookup(label,exact,kind);}
    if(!hit||hit.enabled==='false'){
      // Synthetic app only. Bounded semantic metadata helps diagnose label
      // changes without logging any viewer password or raw screenshots.
      const xml=dump();
      const labels=await page.evaluate(xml=>Array.from(
        new DOMParser().parseFromString(xml,'application/xml').querySelectorAll('node')
      ).map(n=>['class','text','content-desc','hint','bounds','enabled'].map(k=>n.getAttribute(k)||'').join(' | '))
       .filter(s=>s.trim()).slice(0,40),xml);
      console.log('Synthetic visible node descriptors:',labels.join('\n'));
      throw new Error('Visible enabled label unavailable: '+label);
    }
    const p=point(hit.x,hit.y); await page.mouse.click(p.x,p.y); await page.waitForTimeout(500);
  };
  const baseline = await canvas.screenshot();
  await clickLabel('Manuelles Aufmaß');
  assert.match(dump(), /Rechteck ausmessen/);
  await clickLabel('Meter');
  assert.match(dump(), /0,001 bis 999,999 m/);
  const reportFields = async label => {
    const nodes=await uiNodes();
    console.log('Synthetic field focus evidence:',JSON.stringify({label,
      viewport:scrollBounds(nodes)||null,
      fields:edits(nodes).map(n=>({text:n.text,desc:n.desc,focused:n.focused,
        bounds:[n.l,n.t,n.r,n.b]}))}));
  };
  const waitFocusedEmpty = async (label,previous=null) => {
    for(let i=0;i<5;i++){
      const fields=edits(await uiNodes());
      const current=fields.find(n=>n.focused);
      const prior=previous===null?null:fields.find(n=>n.text===previous);
      // First field must be the first observed native EditText. Subsequent
      // fields must be empty and after the preceding field when still visible.
      if(current && current.text==='' &&
         (previous===null ? fields[0]===current : !prior||current.y>prior.y)){
        console.log('Native EditText focus verified before browser input:',label);
        await page.waitForTimeout(500);
        return true;
      }
      await page.waitForTimeout(350);
    }
    return false;
  };
  const focusForInput = async (label,previous=null) => {
    if(await waitFocusedEmpty(label,previous))return;
    // One bounded retry using the actual visible field position, never ADB.
    await clickLabel(label,true,'field');
    if(await waitFocusedEmpty(label,previous))return;
    await reportFields(label);
    throw new Error('Native empty EditText focus unavailable before browser input: '+label);
  };
  const verifyTyped = async expected => {
    for(let i=0;i<8;i++){
      const fields=edits(await uiNodes());
      if(fields.some(n=>n.focused&&n.text===expected)){
        console.log('Browser input observed in actual focused native EditText:',expected);
        return;
      }
      await page.waitForTimeout(350);
    }
    await reportFields(expected);
    throw new Error('Browser typed value not visible in focused native EditText: '+expected);
  };
  const focusNext = async (previous,label) => {
    const before=edits(await uiNodes());
    assert(before.some(n=>n.text===previous),'Previous field value not visible');
    await page.keyboard.press('Tab');
    await page.waitForTimeout(400);
    let fields=edits(await uiNodes());
    const nextFocused = nodes => {
      const current=nodes.find(n=>n.focused);
      const prior=nodes.find(n=>n.text===previous);
      return current && current.text==='' && (!prior || current.y>prior.y);
    };
    if(nextFocused(fields))return;
    if(fields.some(n=>n.focused&&n.text===previous)){
      // Flutter declares TextInputAction.next for length and width.
      await page.keyboard.press('Enter');
      await page.waitForTimeout(400);
      fields=edits(await uiNodes());
      if(nextFocused(fields))return;
    }
    // If native focus is not announced, dismiss/scroll the actual visible
    // form and click the next observed ordered field using browser input.
    // This also handles a soft IME that clips the next field to a few pixels.
    await drag('down');
    await clickLabel(label,true,'field');
  };
  await clickLabel('Länge',true,'field');
  await focusForInput('Länge');
  await page.keyboard.type('4',{delay:100}); await verifyTyped('4');
  await focusNext('4','Breite');
  await focusForInput('Breite','4');
  await page.keyboard.type('3',{delay:100}); await verifyTyped('3');
  await focusNext('3','Höhe');
  await focusForInput('Höhe','3');
  await page.keyboard.type('2.5',{delay:100}); await verifyTyped('2.5');
  await page.keyboard.press('Enter');
  await page.waitForTimeout(500);
  const viewport=scrollBounds(await uiNodes());
  if(viewport&&viewport.b<map.referenceHeight*.75){
    // Emulator browser keyboard Escape is Android Back; only send it when
    // the real accessibility viewport proves the soft IME is still open.
    await page.keyboard.press('Escape');
    await page.waitForTimeout(500);
    const afterEscape=await uiNodes();
    assert(afterEscape.some(n=>n.desc==='Aufmaß'),'Measurement worksheet lost after keyboard dismissal');
    const remaining=scrollBounds(afterEscape);
    if(remaining&&remaining.b<map.referenceHeight*.75)await drag('down');
  }
  const fieldValues = async () => {
    const xml=dump();
    return page.evaluate(xml=>{
      const fields=Array.from(new DOMParser().parseFromString(xml,'application/xml').querySelectorAll('node'))
       .filter(n=>n.getAttribute('class')==='android.widget.EditText'&&n.getAttribute('enabled')==='true')
       .map(n=>{
         const b=n.getAttribute('bounds')?.match(/\[(\d+),(\d+)\]\[(\d+),(\d+)\]/);
         return b?{top:Number(b[2]),bottom:Number(b[4]),text:(n.getAttribute('text')||'').trim().replace(',','.')}:null;
       }).filter(n=>n&&n.bottom>n.top).sort((a,b)=>a.top-b.top);
      return fields.length===3?fields.map(n=>n.text):[];
    },xml);
  };
  let entered=await fieldValues();
  const expected=['4','3','2.5'];
  const exactValues=()=>entered.length===3&&entered.every((v,i)=>v===expected[i]);
  for(let i=0;i<4&&!exactValues();i++){await drag('down');entered=await fieldValues();}
  for(let i=0;i<6&&!exactValues();i++){await drag('up');entered=await fieldValues();}
  assert.deepEqual(entered,expected,'Actual three visible Android EditText values');
  console.log('Browser input verified in actual Android UI: 4, 3, 2.5 m');
  const closed = nodes => nodes.some(n=>n.kind==='android.widget.CheckBox'&&
    n.desc.includes('Kontur schließen')&&n.checked);
  await clickLabel('Kontur schließen',false,'android.widget.CheckBox');
  let nodes=await uiNodes();
  if(!closed(nodes)){
    await clickLabel('Kontur schließen',false,'android.widget.CheckBox');
    nodes=await uiNodes();
  }
  assert(closed(nodes),'Native contour checkbox not checked after browser input');
  console.log('Browser click verified native contour checked=true');
  // SketchPreview._result intentionally exposes spoken units on Android
  // (Meter/Quadratmeter/Kubikmeter) while the visible Text displays m/m²/m³.
  // Require exact result lines, never a substring of the formula.
  const aliases=[['14 m','14 Meter'],['12 m²','12 Quadratmeter'],['30 m³','30 Kubikmeter']];
  const titles=['Umfang','Fläche','Volumen'];
  const observed=aliases.map(()=>null);
  const titleSeen=titles.map(()=>false);
  const inspectPreview=current=>{
    for(const n of current){
      const lines=[n.text,n.desc].flatMap(s=>s.split('\n')).map(s=>s.trim());
      for(let i=0;i<aliases.length;i++){
        if(lines.includes(titles[i]))titleSeen[i]=true;
        const match=lines.find(s=>aliases[i].includes(s));
        if(match)observed[i]=match;
      }
    }
  };
  inspectPreview(nodes);
  for(let i=0;i<8&&(!observed.every(Boolean)||!titleSeen.every(Boolean));i++){
    await drag('down');nodes=await uiNodes();inspectPreview(nodes);
  }
  if(!observed.every(Boolean)||!titleSeen.every(Boolean)){
    console.log('Synthetic preview evidence:',JSON.stringify({observed,titleSeen,
      visible:nodes.filter(n=>n.text||n.desc).slice(0,40).map(n=>({text:n.text,desc:n.desc,checked:n.checked}))}));
    throw new Error('All three exact visible measurement result labels were not observed');
  }
  console.log('Native visible result labels:',observed.join(' / '));
  const changed=await canvas.screenshot();
  assert.notDeepEqual(baseline, changed);
  console.log('Wrong VNC password rejected; browser mouse+keyboard entered 4 × 3 × 2.5 m, closed contour, visible totals 14 m / 12 m² / 30 m³.');
} finally {
  await browser.close();
}
