import { chromium } from '../../tests/e2e/node_modules/playwright/index.mjs';
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import assert from 'node:assert/strict';
import {dimensions,has,metreForm,orderedFields,exactField,fieldState,uniqueTarget,sameTarget,clickUntil} from './browser-state.mjs';

const [engine, name, url, log] = process.argv.slice(2);
assert(['docker','podman'].includes(engine),'Invalid QA engine');
assert(/^craftos-mobile-[A-Za-z0-9]+-emulator$/.test(name),'Invalid scoped emulator name');
assert.equal(url,'http://127.0.0.1:6081/vnc.html?autoconnect=1&resize=scale','QA viewer must be loopback');
const cmd = (...args) => { try { return execFileSync(engine, args, { encoding:'utf8',timeout:20000,stdio:['ignore','pipe','pipe'] }); } catch { throw new Error('Read-only QA probe failed'); } };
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
  assert(dump().includes('Systemstatus'),'Expected synthetic system status not visible');
  const screenshot = () => { try { return execFileSync(engine, ['exec', name, 'adb', '-s',
      'emulator-5554', 'exec-out', 'screencap', '-p'], { maxBuffer: 8 * 1024 * 1024,timeout:20000,stdio:['ignore','pipe','pipe'] }).toString('base64'); } catch { throw new Error('Read-only framebuffer probe failed'); } };
  // Locate the actual Android framebuffer inside the VNC desktop by comparing
  // a read-only Android screenshot with sparse stable-color framebuffer points.
  // This avoids assuming host DPI, Qt window position or emulator zoom.
  const calibrate = async () => {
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
  return { map, point, box };
  };
  const sameBox = (a,b) => a && b && ['x','y','width','height'].every(k => a[k] === b[k]);
  const freshPoint = async (target) => {
    const {map,point,box} = await calibrate();
    assert(target.x > 0 && target.x < map.referenceWidth &&
      target.y > 0 && target.y < map.referenceHeight,'Native point outside framebuffer');
    assert(sameBox(box,await canvas.boundingBox()),'Canvas moved during calibration');
    return {point:point(target.x,target.y),box};
  };
  const uiNodes = async () => page.evaluate(xml=>{
    const doc=new DOMParser().parseFromString(xml,'application/xml');
    if(doc.querySelector('parsererror'))throw new Error('Invalid accessibility XML');
    return Array.from(doc.querySelectorAll('node')).map(n=>{
      const match=n.getAttribute('bounds')?.match(/^\[(\d+),(\d+)\]\[(\d+),(\d+)\]$/);
      if(!match)return null;
      const [l,t,r,b]=match.slice(1).map(Number);
      if(r<=l||b<=t)return null;
      return {l,t,r,b,x:(l+r)/2,y:(t+b)/2,kind:n.getAttribute('class'),
        text:(n.getAttribute('text')||'').trim(),desc:(n.getAttribute('content-desc')||'').trim(),
        hint:(n.getAttribute('hint')||'').trim(),pkg:n.getAttribute('package'),
        focused:n.getAttribute('focused')==='true',enabled:n.getAttribute('enabled')==='true',
        checked:n.getAttribute('checked')==='true'};
    }).filter(n=>n&&n.pkg==='de.craftos.craftos_mobile');
  },dump());
  const pause = () => page.waitForTimeout(500);
  const click = async (target,locate) => {
    const {point:p,box}=await freshPoint(target);
    // Re-read the exact accessibility target after the potentially expensive
    // framebuffer search; fail closed if UI state/geometry changed.
    assert(sameTarget(target,locate(await uiNodes())),'Native target changed during calibration');
    assert(sameBox(box,await canvas.boundingBox()),'Canvas moved before browser click');
    await page.mouse.click(p.x,p.y);
  };
  const action = (locate,expected) => clickUntil({read:uiNodes,locate,click,expected,pause});
  const baseline=await canvas.screenshot();
  await action(n=>uniqueTarget(n,'Manuelles Aufmaß'),n=>has(n,'Rechteck ausmessen')&&has(n,'Aufmaß'));
  console.log('Native measurement worksheet reached by browser click');
  await action(n=>uniqueTarget(n,'Meter'),metreForm);
  console.log('Native metre form confirmed before typing');
  const expected=['4','3','2.5'];
  const normalize=s=>s.trim().replace(',','.');
  for(let i=0;i<dimensions.length;i++){
    const label=dimensions[i];
    await action(n=>exactField(n,label),n=>fieldState(n,label,''));
    // Never use Tab/Enter to guess next field; verify the exact editable
    // identity once more immediately before sending browser keyboard events.
    assert(fieldState(await uiNodes(),label,''),'Exact native field focus missing');
    await page.keyboard.type(expected[i],{delay:100});
    let observed=false;
    for(let k=0;k<8;k++){await pause();if(fieldState(await uiNodes(),label,expected[i])){observed=true;break;}}
    assert(observed,'Exact focused native field did not receive expected browser input');
    console.log('Exact native field value confirmed:',label);
    // Dismiss soft keyboard using the browser only. The full ordered triplet
    // must be present afterwards, with earlier values preserved.
    let fields=orderedFields(await uiNodes());
    if(!fields){await page.keyboard.press('Escape');await pause();fields=orderedFields(await uiNodes());}
    assert(fields,'Complete native metre triplet unavailable');
    assert.deepEqual(fields.map(n=>normalize(n.text)),expected.map((x,j)=>j<=i?x:''));
  }
  const closed = nodes => nodes.some(n=>n.kind==='android.widget.CheckBox'&&n.enabled&&
    (n.desc==='Kontur schließen'||n.text==='Kontur schließen')&&n.checked);
  await action(n=>uniqueTarget(n,'Kontur schließen','android.widget.CheckBox'),closed);
  assert(closed(await uiNodes()),'Native contour not checked');
  const aliases=[['14 m','14 Meter'],['12 m²','12 Quadratmeter'],['30 m³','30 Kubikmeter']];
  const titles=['Umfang','Fläche','Volumen'];
  const observed=aliases.map(()=>false),titleSeen=titles.map(()=>false);
  for(let attempt=0;attempt<=8;attempt++){
    const nodes=await uiNodes();
    for(const n of nodes){
      const lines=[n.text,n.desc].flatMap(x=>x.split('\n')).map(x=>x.trim());
      for(let i=0;i<aliases.length;i++){
        if(lines.includes(titles[i]))titleSeen[i]=true;
        if(lines.some(x=>aliases[i].includes(x)))observed[i]=true;
      }
    }
    if(observed.every(Boolean)&&titleSeen.every(Boolean))break;
    if(attempt===8)break;
    const scroll=nodes.filter(n=>n.kind==='android.widget.ScrollView');
    assert.equal(scroll.length,1,'Unique native worksheet viewport unavailable');
    const q=scroll[0],{map,point,box}=await calibrate();
    assert(sameTarget(q,(await uiNodes()).find(n=>n.kind==='android.widget.ScrollView')),'Viewport changed during calibration');
    assert(q.b<=map.referenceHeight&&q.r<=map.referenceWidth&&sameBox(box,await canvas.boundingBox()),'Viewport outside framebuffer');
    const x=q.l+Math.min(48,(q.r-q.l)/2),p=point(x,q.t+(q.b-q.t)*.8),r=point(x,q.t+(q.b-q.t)*.22);
    await page.mouse.move(p.x,p.y);await page.mouse.down();await page.mouse.move(r.x,r.y,{steps:18});await page.mouse.up();await pause();
  }
  assert(observed.every(Boolean)&&titleSeen.every(Boolean),'All exact native measurement result labels not observed');
  assert.notDeepEqual(baseline,await canvas.screenshot());
  console.log('Browser input verified: 4 × 3 × 2.5 m, checked contour and exact visible totals.');
} finally {
  await browser.close();
}
