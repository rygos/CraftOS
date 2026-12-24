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
  const direct=nodes.filter(n=>n.enabled&&n.kind==='android.widget.EditText'&&
    [n.desc,n.hint].some(v=>[label,label+', Meter',label+' Meter'].includes(v)));
  if(direct.length>1)return null;
  const ordered=orderedFields(nodes);
  if(direct.length===1)return ordered && ordered[i]!==direct[0] ? null : direct[0];
  return ordered?.[i]??null;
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
