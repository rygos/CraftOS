import { chromium } from '../../tests/e2e/node_modules/playwright/index.mjs';
import { execFileSync } from 'node:child_process';
import fs from 'node:fs';
import assert from 'node:assert/strict';
import {dimensions,has,metreForm,orderedFields,exactField,fieldState,uniqueTarget,sameTarget,clickUntil,locateFramebuffer} from './browser-state.mjs';

// Diagnostics are a closed vocabulary of operation names, never exception,
// credentials, native XML, DOM locator, screenshot or log values.
const phases = new Set(['startup','wrong-credential','authorized-viewer','frame','system-status',
  'worksheet','metre-form','field-length','field-width','field-height','contour','measure-results','cleanup']);
const steps = new Set(['arguments','credential-file','network-check','browser-launch','page-open',
  'input-ready','fill','submit','denial-check','reload','canvas-ready','canvas-size','native-read',
  'baseline','target-locate','native-state','screenshot','calibrate','canvas-box','native-point',
  'native-recheck','canvas-recheck','hit-test','browser-click','focus','keyboard','value',
  'triplet','dismiss-keyboard','closure','results','scroll-target','scroll-geometry','drag',
  'visual-change','browser-close']);
let phase='startup', step='arguments', fieldEvidence=null, calibrationEvidence=null;
const mark = (nextPhase,nextStep) => { phase=nextPhase; step=nextStep; fieldEvidence=null; calibrationEvidence=null; };
const markStep = nextStep => { step=nextStep; };
function safeCalibration(attempt) {
  const reasons=new Set(['dimensions','lengths','distribution','search-domain','no-best','match-rejected','match']);
  const names=['dimensions','lengths','samples','columns','rows','colors',
    'edgeEvidence','reducedPalette','singleDistinctive','edgeGridA','edgeGridB','searchDomain','best','error','competitor','margin'];
  const reason=reasons.has(attempt?.reason)?attempt.reason:'unknown';
  return 'calibration='+reason+names.map(name=>{
    const value=attempt?.checks?.[name];
    return ' '+name+'='+(value===true?'yes':value===false?'no':'unknown');
  }).join('');
}
function safeFailure(error) {
  const category = error instanceof assert.AssertionError ? 'assertion' :
    error?.name === 'TimeoutError' ? 'timeout' : 'operation';
  return 'Browser QA failed phase='+ (phases.has(phase)?phase:'unknown')+
    ' step='+ (steps.has(step)?step:'unknown')+' category='+category+
    (fieldEvidence===null?'': ' lastFieldObservation metre='+fieldEvidence.metre+
      ' ids='+fieldEvidence.ids+' triplet='+fieldEvidence.triplet+
      ' focus='+fieldEvidence.focus+' value='+fieldEvidence.value)+
    (step==='calibrate'&&calibrationEvidence!==null?' '+calibrationEvidence:'');
}

async function main() {
const [engine, name, url, log] = process.argv.slice(2);
assert(['docker','podman'].includes(engine),'Invalid QA engine');
assert(/^craftos-mobile-[A-Za-z0-9]+-emulator$/.test(name),'Invalid scoped emulator name');
assert.equal(url,'http://127.0.0.1:6081/vnc.html?autoconnect=1&resize=scale','QA viewer must be loopback');
const cmd = (...args) => { try { return execFileSync(engine, args, { encoding:'utf8',timeout:20000,stdio:['ignore','pipe','pipe'] }); } catch { throw new Error('Read-only QA probe failed'); } };
const adb = (...args) => cmd('exec', name, 'adb', '-s', 'emulator-5554', ...args);
markStep('credential-file');
const password = fs.readFileSync(log, 'utf8').match(/One-time local VNC password: (\S+)/)?.[1];
assert(password && password.length === 8);
markStep('network-check');
assert.equal(cmd('inspect','--format','{{.HostConfig.NetworkMode}}',name).trim(), 'none');
const dump = () => {
  adb('shell','uiautomator','dump','/sdcard/window.xml');
  return adb('shell','cat','/sdcard/window.xml');
};
markStep('browser-launch');
const browser = await chromium.launch({ headless: true });
let primaryFailure = false;
try {
  markStep('page-open');
  const page = await browser.newPage({ viewport: { width: 1100, height: 1500 } });
  await page.goto(url);
  mark('wrong-credential','input-ready');
  const input = page.locator('#noVNC_password_input');
  await input.waitFor({ timeout: 30000 });
  markStep('fill');
  await input.fill('wrong123');
  markStep('submit');
  await page.locator('#noVNC_credentials_button').click();
  markStep('denial-check');
  await page.waitForFunction(() => document.querySelector('#noVNC_status')?.classList.contains('noVNC_status_error'), undefined, { timeout: 30000 });
  mark('authorized-viewer','reload');
  await page.reload();
  markStep('input-ready');
  await input.waitFor({ timeout: 30000 });
  markStep('fill');
  try {
    await input.fill(password);
  } catch {
    throw new Error('VNC password input unavailable');
  }
  markStep('submit');
  await page.locator('#noVNC_credentials_button').click();
  mark('frame','canvas-ready');
  const canvas = page.locator('#noVNC_container canvas');
  await canvas.waitFor({ timeout: 30000 });
  markStep('canvas-size');
  await page.waitForFunction(() => {
    const c = document.querySelector('#noVNC_container canvas');
    return c && c.width === 1024 && c.height === 1440;
  });
  mark('system-status','native-read');
  assert(dump().includes('Systemstatus'),'Expected synthetic system status not visible');
  const screenshot = () => { try { return execFileSync(engine, ['exec', name, 'adb', '-s',
      'emulator-5554', 'exec-out', 'screencap', '-p'], { maxBuffer: 8 * 1024 * 1024,timeout:20000,stdio:['ignore','pipe','pipe'] }).toString('base64'); } catch { throw new Error('Read-only framebuffer probe failed'); } };
  // Locate the actual Android framebuffer inside the VNC desktop by comparing
  // a read-only Android screenshot with sparse stable-color framebuffer points.
  // This avoids assuming host DPI, Qt window position or emulator zoom.
  const calibrate = async () => {
    markStep('screenshot');
    const reference=screenshot();
    markStep('calibrate');
    calibrationEvidence=null;
    const attempt=await page.evaluate(locateFramebuffer,{reference,diagnostic:true});
    calibrationEvidence=safeCalibration(attempt);
    const map=attempt?.map;
  assert(map && map.meanError < 45 && map.margin>=12 && map.width > 0, 'Could not verify Android framebuffer location');
  markStep('canvas-box');
  const box = await canvas.boundingBox();
  assert(box);
  const point = (x,y) => ({
    x:box.x+(map.left+x*map.width/map.referenceWidth)*box.width/map.canvasWidth,
    y:box.y+(map.top+y*map.width/map.referenceWidth)*box.height/map.canvasHeight,
  });
  return { map, point, box };
  };
  const sameBox = (a,b) => a && b && ['x','y','width','height'].every(k => a[k] === b[k]);
  const hitCanvas = async (p,map,box) => {
    markStep('hit-test');
    assert(Number.isFinite(p.x)&&Number.isFinite(p.y)&&p.x>box.x&&p.x<box.x+box.width&&
      p.y>box.y&&p.y<box.y+box.height,'Mapped point outside canvas bounds');
    assert(await page.evaluate(({p,map,box})=>{
      const c=document.querySelector('#noVNC_container canvas'),r=c?.getBoundingClientRect();
      return Boolean(c&&r&&c.width===map.canvasWidth&&c.height===map.canvasHeight&&
        r.x===box.x&&r.y===box.y&&r.width===box.width&&r.height===box.height&&
        p.x>0&&p.x<innerWidth&&p.y>0&&p.y<innerHeight&&document.elementFromPoint(p.x,p.y)===c);
    },{p,map,box}),'Mapped point not on current visible framebuffer canvas');
  };
  const freshPoint = async (target) => {
    const {map,point,box} = await calibrate();
    markStep('native-point');
    assert(target.x > 0 && target.x < map.referenceWidth &&
      target.y > 0 && target.y < map.referenceHeight,'Native point outside framebuffer');
    markStep('canvas-recheck');
    assert(sameBox(box,await canvas.boundingBox()),'Canvas moved during calibration');
    return {point:point(target.x,target.y),box,map};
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
        hint:(n.getAttribute('hint')||'').trim(),resourceId:(n.getAttribute('resource-id')||'').trim(),pkg:n.getAttribute('package'),
        focused:n.getAttribute('focused')==='true',enabled:n.getAttribute('enabled')==='true',
        checked:n.getAttribute('checked')==='true'};
    }).filter(n=>n&&n.pkg==='de.craftos.craftos_mobile');
  },dump());
  const pause = () => page.waitForTimeout(500);
  const click = async (target,locate) => {
    const {point:p,box,map}=await freshPoint(target);
    // Re-read the exact accessibility target after the potentially expensive
    // framebuffer search; fail closed if UI state/geometry changed.
    markStep('native-recheck');
    const current=locate(await uiNodes());
    markStep('native-recheck');
    assert(sameTarget(target,current),'Native target changed during calibration');
    markStep('canvas-recheck');
    assert(sameBox(box,await canvas.boundingBox()),'Canvas moved before browser click');
    await hitCanvas(p,map,box);
    markStep('browser-click');
    await page.mouse.click(p.x,p.y);
  };
  const action = (locate,expected) => clickUntil({
    read:()=>{markStep('native-read');return uiNodes();},
    locate:n=>{markStep('target-locate');return locate(n);},click,
    expected:n=>{markStep('native-state');return expected(n);},pause});
  mark('worksheet','baseline');
  const baseline=await canvas.screenshot();
  await action(n=>uniqueTarget(n,'Manuelles Aufmaß'),n=>has(n,'Rechteck ausmessen')&&has(n,'Aufmaß'));
  console.log('Native measurement worksheet reached by browser click');
  mark('metre-form','native-read');
  await action(n=>uniqueTarget(n,'Meter'),metreForm);
  console.log('Native metre form confirmed before typing');
  const expected=['4','3','2.5'];
  const normalize=s=>s.trim().replace(',','.');
  // Retain only fixed yes/no observations from the last field predicate.
  // Never retain raw node values for diagnostics.
  const observeField = (nodes,label,expectedValue) => {
    const field=exactField(nodes,label);
    const ids=['craftos.measurement.length','craftos.measurement.width','craftos.measurement.height'];
    fieldEvidence={
      metre:metreForm(nodes),
      ids:ids.every(id=>nodes.filter(n=>n.resourceId===id).length===1),
      triplet:Boolean(orderedFields(nodes)),
      focus:Boolean(field&&field.focused&&nodes.filter(n=>n.kind==='android.widget.EditText'&&n.focused).length===1),
      value:Boolean(field&&normalize(field.text||'')===expectedValue)
    };
    return fieldState(nodes,label,expectedValue);
  };
  for(let i=0;i<dimensions.length;i++){
    const label=dimensions[i];
    mark(['field-length','field-width','field-height'][i],'native-read');
    await action(n=>exactField(n,label),n=>observeField(n,label,''));
    // Never use Tab/Enter to guess next field; verify the exact editable
    // identity once more immediately before sending browser keyboard events.
    markStep('focus');
    assert(observeField(await uiNodes(),label,''),'Exact native field focus missing');
    markStep('keyboard');
    await page.keyboard.type(expected[i],{delay:100});
    markStep('value');
    let observed=false;
    for(let k=0;k<8;k++){await pause();if(observeField(await uiNodes(),label,expected[i])){observed=true;break;}}
    assert(observed,'Exact focused native field did not receive expected browser input');
    console.log('Exact native field value confirmed:',label);
    // Dismiss soft keyboard using the browser only. The full ordered triplet
    // must be present afterwards, with earlier values preserved.
    markStep('triplet');
    let fields=orderedFields(await uiNodes());
    if(!fields){markStep('dismiss-keyboard');await page.keyboard.press('Escape');await pause();markStep('triplet');fields=orderedFields(await uiNodes());}
    assert(fields,'Complete native metre triplet unavailable');
    assert.deepEqual(fields.map(n=>normalize(n.text)),expected.map((x,j)=>j<=i?x:''));
  }
  const closed = nodes => nodes.some(n=>n.kind==='android.widget.CheckBox'&&n.enabled&&
    (n.desc==='Kontur schließen'||n.text==='Kontur schließen')&&n.checked);
  mark('contour','native-read');
  await action(n=>uniqueTarget(n,'Kontur schließen','android.widget.CheckBox'),closed);
  markStep('closure');
  assert(closed(await uiNodes()),'Native contour not checked');
  mark('measure-results','results');
  const aliases=[['14 m','14 Meter'],['12 m²','12 Quadratmeter'],['30 m³','30 Kubikmeter']];
  const titles=['Umfang','Fläche','Volumen'];
  const observed=aliases.map(()=>false),titleSeen=titles.map(()=>false);
  for(let attempt=0;attempt<=8;attempt++){
    markStep('results');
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
    markStep('scroll-target');
    const scroll=nodes.filter(n=>n.kind==='android.widget.ScrollView');
    assert.equal(scroll.length,1,'Unique native worksheet viewport unavailable');
    const q=scroll[0],{map,point,box}=await calibrate();
    markStep('native-recheck');
    assert(sameTarget(q,(await uiNodes()).find(n=>n.kind==='android.widget.ScrollView')),'Viewport changed during calibration');
    markStep('scroll-geometry');
    assert(q.b<=map.referenceHeight&&q.r<=map.referenceWidth&&sameBox(box,await canvas.boundingBox()),'Viewport outside framebuffer');
    const x=q.l+Math.min(48,(q.r-q.l)/2),p=point(x,q.t+(q.b-q.t)*.8),r=point(x,q.t+(q.b-q.t)*.22);
    for(let i=0;i<=4;i++)await hitCanvas({x:p.x+(r.x-p.x)*i/4,y:p.y+(r.y-p.y)*i/4},map,box);
    markStep('drag');
    await page.mouse.move(p.x,p.y);await page.mouse.down();await page.mouse.move(r.x,r.y,{steps:18});await page.mouse.up();await pause();
  }
  markStep('results');
  assert(observed.every(Boolean)&&titleSeen.every(Boolean),'All exact native measurement result labels not observed');
  markStep('visual-change');
  assert.notDeepEqual(baseline,await canvas.screenshot());
  console.log('Browser input verified: 4 × 3 × 2.5 m, checked contour and exact visible totals.');
} catch (error) {
  primaryFailure=true;
  throw error;
} finally {
  if(primaryFailure) {
    // Preserve the original operation marker even if closing also fails.
    try { await browser.close(); } catch { console.error('Browser close failed during cleanup.'); }
  } else {
    mark('cleanup','browser-close');
    await browser.close();
  }
}
}
try {
  await main();
} catch (error) {
  // Playwright and child-process error objects can include credentials,
  // paths or UI content. Never emit their message, stack or actual values.
  console.error(safeFailure(error));
  process.exitCode = 1;
}
