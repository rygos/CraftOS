import test from 'node:test';
import assert from 'node:assert/strict';
import {metreForm,orderedFields,exactField,fieldState,sameTarget,uniqueTarget,clickUntil,locateFramebuffer} from '../../qa/mobile-331/browser-state.mjs';
const node=(props={})=>({kind:'label',text:'',desc:'',hint:'',resourceId:'',l:10,t:0,r:200,b:30,enabled:true,focused:false,checked:false,pkg:'de.craftos.craftos_mobile',...props});
const form=()=>[node({text:'Aufmaß'}),node({text:'0,001 bis 999,999 m · max. 3 Nachkommastellen'}),...Array.from({length:3},(_,i)=>node({kind:'android.widget.EditText',resourceId:'craftos.measurement.'+['length','width','height'][i],t:100+i*50,b:140+i*50}))];
test('current identity needs complete aligned metre triplet',()=>{
 const nodes=form();
 assert(metreForm(nodes));
 assert.equal(exactField(nodes,'Breite'),nodes[3]);
 assert.equal(exactField(nodes.slice(0,4),'Breite'),null);
 nodes[4].l+=30;
 assert.equal(orderedFields(nodes),null);
 assert.equal(exactField(nodes,'Breite'),null);
});
test('native ID identity rejects conflicting labels and duplicates',()=>{
 const nodes=form();
 nodes[3].hint='Breite, Meter';
 assert.equal(exactField(nodes,'Breite'),nodes[3]);
 nodes[2].hint='Breite, Meter';
 assert.equal(exactField(nodes,'Breite'),null);
});
test('reject wrong focus, nonempty expected or extra focused edit',()=>{
 const nodes=form();
 nodes[3].focused=true;
 assert(fieldState(nodes,'Breite',''));
 assert(!fieldState(nodes,'Höhe',''));
 nodes[3].text='2,5';
 assert(fieldState(nodes,'Breite','2.5'));
 assert(!fieldState(nodes,'Breite',''));
 nodes[4].focused=true;
 assert(!fieldState(nodes,'Breite','2.5'));
});
test('unique exact enabled target and geometry changes',()=>{
 const a=node({text:'Meter'});
 assert.equal(uniqueTarget([a],'Meter'),a);
 assert.equal(uniqueTarget([a,{...a}],'Meter'),null);
 assert.equal(uniqueTarget([{...a,enabled:false}],'Meter'),null);
 assert(sameTarget(a,{...a}));
 assert(!sameTarget(a,{...a,t:1}));
 assert(!sameTarget(a,{...a,resourceId:'craftos.measurement.width'}));
});
test('single retry only after bounded state polling',async()=>{
 let clicks=0,pauses=0;
 const read=async()=>[{status:clicks>=2}];
 await clickUntil({read,locate:()=>({}),click:async()=>clicks++,expected:n=>n[0].status,pause:async()=>pauses++,attempts:3});
 assert.equal(clicks,2);assert.equal(pauses,4);
});
test('already reached no toggle; absent state stops after two clicks',async()=>{
 let clicks=0;
 const common={read:async()=>[],locate:()=>({}),click:async()=>clicks++,pause:async()=>{},attempts:2};
 await clickUntil({...common,expected:()=>true});
 assert.equal(clicks,0);
 await assert.rejects(clickUntil({...common,expected:()=>false}),/bounded browser click retry/);
 assert.equal(clicks,2);
});

test('reject all legacy unlabeled fields, partial, duplicate or contradictory IDs',()=>{
 const nodes=form();
 for(const field of nodes.slice(2))field.resourceId='';
 assert.equal(exactField(nodes,'Breite'),null);
 nodes[2].resourceId='craftos.measurement.length';
 assert.equal(exactField(nodes,'Länge'),null);
 nodes[3].resourceId='craftos.measurement.width';
 nodes[4].resourceId='craftos.measurement.width';
 assert.equal(exactField(nodes,'Breite'),null);
 nodes[4].resourceId='craftos.measurement.height';
 assert.equal(exactField(nodes,'Breite'),nodes[3]);
 // A duplicate identifier outside the editable triplet also invalidates the proof.
 nodes[0].resourceId='craftos.measurement.width';
 assert.equal(exactField(nodes,'Breite'),null);
 nodes[0].resourceId='';
 nodes[3].resourceId='craftos.measurement.height';
 nodes[4].resourceId='craftos.measurement.width';
 assert.equal(exactField(nodes,'Höhe'),null);
 nodes[3].resourceId='craftos.measurement.width';
 nodes[4].resourceId='craftos.measurement.height';
 nodes[2].hint='Breite, Meter';
 assert.equal(exactField(nodes,'Länge'),null);
 nodes[2].hint='Länge, Meter';
 assert.equal(exactField(nodes,'Länge'),nodes[2]);
 nodes[2].desc='Breite, Meter';
 assert.equal(exactField(nodes,'Länge'),null);
 nodes[2].desc='';
 nodes[2].hint='arbitrary';
 assert.equal(exactField(nodes,'Breite'),null);
});
function frame({repeat=false,uniform=false}={}){
 const rw=192,rh=240,tw=repeat?432:240,th=288;
 const data=new Uint8ClampedArray(rw*rh*4),pixels=new Uint8ClampedArray(tw*th*4);
 // Stable distinct cells, asymmetric deterministic pattern, contrasting surround.
 for(let y=0;y<rh;y++)for(let x=0;x<rw;x++){
   const k=Math.floor(x/24)+8*Math.floor(y/20);
   const v=uniform?[70,70,70]:[(k*73+17)%256,(k*37+81)%256,(k*113+53)%256];
   data.set([...v,255],(y*rw+x)*4);
 }
 pixels.fill(7);
 for(const left of repeat?[16,224]:[16])for(let y=0;y<rh;y++){
   pixels.set(data.subarray(y*rw*4,(y+1)*rw*4),((y+24)*tw+left)*4);
 }
 return {data,pixels,rw,rh,tw,th};
}
test('distinct unique framebuffer calibrated; repeating and uniform rejected',async()=>{
 const map=await locateFramebuffer({fixture:frame()});
 assert(map&&map.left===16&&map.top===24&&map.width===192&&map.margin>=12);
 assert.equal(await locateFramebuffer({fixture:frame({repeat:true})}),null);
 assert.equal(await locateFramebuffer({fixture:frame({uniform:true})}),null);
});
