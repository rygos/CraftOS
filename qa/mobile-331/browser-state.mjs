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

// Legacy native XML does not expose edit labels. Only the complete,
// vertically disjoint, aligned triplet on the verified metre form permits
// identity by the source-defined order. Never infer identity from a partial list.
export function orderedFields(nodes) {
  if(!metreForm(nodes))return null;
  const fields=nodes.filter(n=>n.enabled&&n.kind==='android.widget.EditText').sort((a,b)=>a.t-b.t);
  if(fields.length!==3||fields[0].b>fields[1].t||fields[1].b>fields[2].t||
      fields.some(f=>Math.abs(f.l-fields[0].l)>=20||Math.abs(f.r-fields[0].r)>=20))return null;
  return fields;
}
export function exactField(nodes,label) {
  const i=dimensions.indexOf(label);
  if(i<0||!metreForm(nodes))return null;
  const names=n=>dimensions.filter(name=>[n.desc,n.hint].some(v=>[name,name+', Meter',name+' Meter'].includes(v)));
  const direct=nodes.filter(n=>n.enabled&&n.kind==='android.widget.EditText'&&names(n).includes(label));
  if(direct.length>1)return null;
  const ordered=orderedFields(nodes);
  if(direct.length===1)return names(direct[0]).length!==1 || (ordered && ordered[i]!==direct[0]) ? null : direct[0];
  // Legacy order is used only when every field is fully unlabeled. A
  // mixture of direct and missing/contradictory hints is not legacy proof.
  if(!ordered||ordered.some(n=>n.desc||n.hint))return null;
  return ordered[i];
}
export const fieldState = (nodes,label,expected) => {
  const field=exactField(nodes,label);
  return Boolean(field&&field.focused&&(field.text||'').trim().replace(',','.')===expected&&
    nodes.filter(n=>n.kind==='android.widget.EditText'&&n.focused).length===1);
};
export const sameTarget = (a,b) => Boolean(a&&b&&['l','t','r','b','kind','text','desc','hint','enabled','focused','checked','pkg'].every(k=>a[k]===b[k]));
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
export async function locateFramebuffer({reference,fixture=null}) {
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
  if(![rw,rh,tw,th].every(n=>Number.isSafeInteger(n)&&n>=80&&n<=2048)||data.length!==rw*rh*4||pixels.length!==tw*th*4)return null;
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
    if(samples.length<12||new Set(samples.map(p=>p.gx)).size<4||new Set(samples.map(p=>p.gy)).size<4||new Set(samples.map(p=>p.c.map(v=>Math.floor(v/32)).join(','))).size<3)return null;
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
    if(!Number.isFinite(best.error))return null;
    const alternative=search(best);
    const divisor=selected.length*3;
    // This is a conservative observational match, not a proof of every
    // possible transform. Decline low-contrast or competing positions.
    if(best.error/divisor>=45 || !Number.isFinite(alternative.error) ||
       (alternative.error-best.error)/divisor<12)return null;
    return {...best, referenceWidth:rw, referenceHeight:rh, canvasWidth:tw, canvasHeight:th,
      meanError:best.error/divisor, margin:(alternative.error-best.error)/divisor};
}
