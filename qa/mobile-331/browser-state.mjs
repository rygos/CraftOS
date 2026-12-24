import assert from 'node:assert/strict';

export const dimensions = ['Länge','Breite','Höhe'];
const strings = n => [n.text,n.desc,n.hint];
export const has = (nodes,value) => nodes.some(n=>strings(n).includes(value));
export const metreForm = nodes => has(nodes,'Aufmaß') &&
  has(nodes,'0,001 bis 999,999 m · max. 3 Nachkommastellen') &&
  !has(nodes,'Zuerst die gemeinsame Einheit wählen.');

export function uniqueTarget(nodes,label,kind=null) {
  const matches=nodes.filter(n=>n.enabled && (!kind||n.kind===kind) && strings(n).includes(label));
  return matches.length===1 ? matches[0] : null;
}

// Current product #419 exposes stable native IDs even when UIAutomator XML
// omits HintText. Only a complete, aligned, uniquely identified triplet on
// the metre form is accepted; no legacy position-only fallback.
const fieldIds=['craftos.measurement.length','craftos.measurement.width','craftos.measurement.height'];
export function orderedFields(nodes) {
  if(!metreForm(nodes))return null;
  const fields=nodes.filter(n=>n.enabled&&n.kind==='android.widget.EditText').sort((a,b)=>a.t-b.t);
  if(fields.length!==3||fields[0].b>fields[1].t||fields[1].b>fields[2].t||
      fields.some(f=>Math.abs(f.l-fields[0].l)>=20||Math.abs(f.r-fields[0].r)>=20))return null;
  for(let i=0;i<fields.length;i++){
    const field=fields[i],label=dimensions[i];
    if(field.resourceId!==fieldIds[i]||nodes.filter(n=>n.resourceId===fieldIds[i]).length!==1)return null;
    if([field.desc,field.hint].some(v=>v&&![label,label+', Meter',label+' Meter'].includes(v)))return null;
  }
  return fields;
}
export function exactField(nodes,label) {
  const i=dimensions.indexOf(label);
  if(i<0)return null;
  return orderedFields(nodes)?.[i]??null;
}
export const fieldState = (nodes,label,expected) => {
  const field=exactField(nodes,label);
  return Boolean(field&&field.focused&&(field.text||'').trim().replace(',','.')===expected&&
    nodes.filter(n=>n.kind==='android.widget.EditText'&&n.focused).length===1);
};
export const sameTarget = (a,b) => Boolean(a&&b&&['l','t','r','b','kind','text','desc','hint','resourceId','enabled','focused','checked','pkg'].every(k=>a[k]===b[k]));
export async function clickUntil({read,locate,click,expected,pause,attempts=8}) {
  for(let clickNumber=0;clickNumber<2;clickNumber++){
    const current=await read();
    if(expected(current))return;
    const target=locate(current);
    assert(target,'Expected unique enabled native target unavailable');
    await click(target,locate);
    for(let i=0;i<attempts;i++){
      await pause();
      if(expected(await read())) return;
    }
  }
  throw new Error('Expected native state not reached after bounded browser click retry');
}

// Standalone function passed to Playwright page.evaluate; no ambient closures.
export async function locateFramebuffer({reference,fixture=null,diagnostic=false}) {
  // For the isolated browser probe, carry only fixed boolean gate outcomes.
  // Normal callers still receive exactly the previous map-or-null contract.
  const checks={dimensions:null,lengths:null,samples:null,columns:null,rows:null,colors:null,
    edgeEvidence:null,reducedPalette:null,singleDistinctive:null,edgeGridA:null,edgeGridB:null,searchDomain:null,best:null,error:null,competitor:null,margin:null};
  const finish=(map,reason)=>diagnostic?{map,reason,checks}:map;
  let data,pixels,rw,rh,tw,th;
  if(fixture){
    ({data,pixels,rw,rh,tw,th}=fixture);
  }else{
    const target = document.querySelector('#noVNC_container canvas');
    tw = target.width; th = target.height;
    pixels = target.getContext('2d').getImageData(0, 0, tw, th).data;
    const bitmap = await createImageBitmap(await (await fetch('data:image/png;base64,' + reference)).blob());
    const ref = document.createElement('canvas');
    ref.width = bitmap.width; ref.height = bitmap.height;
    rw = ref.width; rh = ref.height;
    const ctx = ref.getContext('2d');
    ctx.drawImage(bitmap, 0, 0);
    data = ctx.getImageData(0, 0, rw, rh).data;
  }
  checks.dimensions=[rw,rh,tw,th].every(n=>Number.isSafeInteger(n)&&n>=80&&n<=2048);
  if(!checks.dimensions)return finish(null,'dimensions');
  checks.lengths=data.length===rw*rh*4&&pixels.length===tw*th*4;
  if(!checks.lengths)return finish(null,'lengths');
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
      if (best && best.weight>=45) samples.push({...best,gx,gy});
    }
    checks.samples=samples.length>=12;
    checks.columns=new Set(samples.map(p=>p.gx)).size>=4;
    checks.rows=new Set(samples.map(p=>p.gy)).size>=4;
    const bucket=c=>c.map(v=>Math.floor(v/32)).join(',');
    const distinctive=new Set(samples.map(p=>bucket(p.c)));
    const colorCount=distinctive.size;
    checks.colors=colorCount>=3;
    checks.singleDistinctive=colorCount===1;
    const bx=Math.floor(rw*.1),by=Math.floor(rh*.5);
    const backgroundStable=dist(background,color(bx-3,by))+dist(background,color(bx+3,by))+
      dist(background,color(bx,by-3))+dist(background,color(bx,by+3))<=60;
    const totalColors=new Set([...distinctive,bucket(background)]).size;
    // The ordinary palette test counts distinctive samples only; a truly
    // binary screen may have a single distinctive bucket plus background.
    checks.reducedPalette=(colorCount===1||colorCount===2)&&backgroundStable&&totalColors>=2&&totalColors<=3;
    if(!checks.samples||!checks.columns||!checks.rows||(!checks.colors&&!checks.reducedPalette))return finish(null,'distribution');
    const selected=samples.sort((a,b)=>b.weight-a.weight).slice(0,42);
    // Keep uniform/background points as geometric constraints as well.
    for (let gy=1; gy<10; gy+=2) for (let gx=1; gx<7; gx+=2) {
      const x=Math.floor(gx*rw/8), y=Math.floor(gy*rh/11);
      selected.push({x,y,c:color(x,y),weight:0});
    }
    // A second interleaved grid samples both sides of broad color regions.
    // Stable distinctive points alone can all sit on one side of a repeated
    // tile, making an offset falsely appear identical.
    for(let gy=0;gy<9;gy++)for(let gx=0;gx<7;gx++){
      const x=Math.floor((gx+(gy%2===0?.73:.29))*rw/7),y=Math.floor((gy+(gx%2===0?.77:.31))*rh/9);
      selected.push({x,y,c:color(x,y),weight:0});
    }
    const beforeEdges=selected.length;
    // Independent high-contrast edge-pair evidence augments broad stable
    // regions; each side is itself locally stable. Keep spatial distribution
    // and cap to two strongest directional edges per cell.
    const used=new Set();
    function edgeGrid(shifted) {
      const edges=[];
      for(let gy=0;gy<(shifted?11:12);gy++)for(let gx=0;gx<(shifted?7:8);gx++){
        const candidates=[null,null];
        for(let y=Math.max(8,Math.floor((gy+(shifted?.5:0))*rh/12)+5);y<Math.min(rh-8,(gy+1+(shifted?.5:0))*rh/12);y+=3){
          for(let x=Math.max(8,Math.floor((gx+(shifted?.5:0))*rw/8)+5);x<Math.min(rw-8,(gx+1+(shifted?.5:0))*rw/8);x+=3){
            for(let axis=0;axis<2;axis++){
              const dx=axis===0?3:0,dy=axis===1?3:0;
              const keyA=(y-dy)*rw+x-dx,keyB=(y+dy)*rw+x+dx;
              if(shifted&&(used.has(keyA)||used.has(keyB)))continue;
              const a=color(x-dx,y-dy),b=color(x+dx,y+dy);
              const contrast=dist(a,b);
              if(contrast<120||candidates[axis]?.contrast>=contrast)continue;
              const stable=dist(a,color(x-dx*2,y-dy*2))+dist(b,color(x+dx*2,y+dy*2))+
                dist(a,color(x-dx+dy,y-dy+dx))+dist(a,color(x-dx-dy,y-dy-dx))+
                dist(b,color(x+dx+dy,y+dy+dx))+dist(b,color(x+dx-dy,y+dy-dx));
              if(stable>60)continue;
              candidates[axis]={gx,gy,axis,contrast,points:[{x:x-dx,y:y-dy,c:a},{x:x+dx,y:y+dy,c:b}]};
            }
          }
        }
        for(const edge of candidates)if(edge){
          edges.push(edge);selected.push(...edge.points);
          if(!shifted)for(const p of edge.points)used.add(p.y*rw+p.x);
        }
      }
      return edges;
    }
    const primaryEdges=edgeGrid(false);
    // A reduced-palette screen cannot rely on palette diversity. Require spatially
    // distributed, directional, locally stable contrast from TWO independently
    // shifted reference grids, with no shared edge sample pixels. The search
    // and acceptance thresholds below are identical for either palette path.
    if(!checks.colors){
      const distributed=edges=>new Set(edges.map(e=>e.gx+','+e.gy)).size>=12&&
        new Set(edges.map(e=>e.gx)).size>=4&&new Set(edges.map(e=>e.gy)).size>=4&&
        [0,1].every(axis=>{
          const directional=edges.filter(e=>e.axis===axis);
          return directional.length>=4&&new Set(directional.map(e=>e.gx)).size>=3&&
            new Set(directional.map(e=>e.gy)).size>=3;
        });
      checks.edgeGridA=distributed(primaryEdges);
      checks.edgeGridB=distributed(edgeGrid(true));
      if(!checks.edgeGridA||!checks.edgeGridB)return finish(null,'distribution');
    }
    checks.edgeEvidence=selected.length>beforeEdges;
    const score=(left,top,width,limit=Infinity)=>{
      const scale=width/rw, height=rh*scale;
      if(width<=0||left<0||top<0||left+width>tw||top+height>th)return Infinity;
      let error=0;
      for(const p of selected){
        const x=left+Math.round(p.x*scale),y=top+Math.round(p.y*scale);
        const i=(y*tw+x)*4;
        error+=Math.abs(p.c[0]-pixels[i])+Math.abs(p.c[1]-pixels[i+1])+Math.abs(p.c[2]-pixels[i+2]);
        if(error>limit)return error;
      }
      return error;
    };
    const minWidth=Math.floor(rw*.38),maxWidth=Math.min(tw,Math.floor(th*rw/rh),Math.floor(rw*1.25));
    checks.searchDomain=minWidth<=maxWidth;
    if(!checks.searchDomain)return finish(null,'search-domain');
    // Keep distinct candidate positions across widths, not just the single
    // best per scale. The best separated competitor receives its own search.
    const distinct=(a,b)=>Math.max(Math.abs(a.left-b.left),Math.abs(a.top-b.top),
      Math.abs(a.left+a.width-b.left-b.width),
      Math.abs(a.top+a.width*rh/rw-b.top-b.width*rh/rw))>=12;
    const search=(exclude=null)=>{
      const candidates=[];
      let best={error:Infinity};
      const consider=(x,y,w)=>{
        const candidate={left:x,top:y,width:w};
        if(exclude&&!distinct(candidate,exclude))return;
        const error=score(x,y,w,best.error);
        if(error<best.error)best={...candidate,error};
      };
      for(let w=minWidth;w<=maxWidth;w+=8){
        let coarse={error:Infinity};
        const height=rh*w/rw;
        for(let y=0;y+height<=th;y+=8)for(let x=0;x+w<=tw;x+=8){
          const c={left:x,top:y,width:w};
          if(exclude&&!distinct(c,exclude))continue;
          const error=score(x,y,w,coarse.error);
          if(error<coarse.error)coarse={...c,error};
        }
        if(Number.isFinite(coarse.error))candidates.push(coarse);
      }
      candidates.sort((a,b)=>a.error-b.error);
      for(const c of candidates.slice(0,12)){
        consider(c.left,c.top,c.width);
        for(let w=c.width-8;w<=c.width+8;w+=2)for(let y=c.top-9;y<=c.top+9;y+=2)for(let x=c.left-9;x<=c.left+9;x+=2)consider(x,y,w);
      }
      if(!Number.isFinite(best.error))return best;
      const coarse=best;
      for(let w=coarse.width-2;w<=coarse.width+2;w++)for(let y=coarse.top-2;y<=coarse.top+2;y++)for(let x=coarse.left-2;x<=coarse.left+2;x++)consider(x,y,w);
      return best;
    };
    const best=search();
    checks.best=Number.isFinite(best.error);
    if(!checks.best)return finish(null,'no-best');
    const alternative=search(best);
    const divisor=selected.length*3;
    checks.error=best.error/divisor<45;
    checks.competitor=Number.isFinite(alternative.error);
    checks.margin=checks.competitor?(alternative.error-best.error)/divisor>=12:null;
    // This is a conservative observational match, not a proof of every
    // possible transform. Decline low-contrast or competing positions.
    if(!checks.error||!checks.competitor||!checks.margin)return finish(null,'match-rejected');
    return finish({...best, referenceWidth:rw, referenceHeight:rh, canvasWidth:tw, canvasHeight:th,
      meanError:best.error/divisor, margin:(alternative.error-best.error)/divisor},'match');
}
