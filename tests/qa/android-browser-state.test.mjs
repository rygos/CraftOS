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

test('calibration diagnostic reports fixed gate evidence without changing map acceptance',async()=>{
 const unique=await locateFramebuffer({fixture:frame(),diagnostic:true});
 assert(unique.map&&unique.reason==='match');
 assert(Object.entries(unique.checks).filter(([k])=>!['reducedPalette','singleDistinctive','edgeGridA','edgeGridB'].includes(k)).every(([,v])=>v===true));
 assert.equal(unique.checks.reducedPalette,false);
 assert.equal(unique.checks.singleDistinctive,false);
 assert.equal(unique.checks.edgeGridA,null);assert.equal(unique.checks.edgeGridB,null);
 const repeat=await locateFramebuffer({fixture:frame({repeat:true}),diagnostic:true});
 assert.equal(repeat.map,null);
 assert.equal(repeat.reason,'match-rejected');
 assert.equal(repeat.checks.error,true);
 assert.equal(repeat.checks.competitor,true);
 assert.equal(repeat.checks.margin,false);
 const uniform=await locateFramebuffer({fixture:frame({uniform:true}),diagnostic:true});
 assert.equal(uniform.map,null);
 assert.equal(uniform.reason,'distribution');
 assert.equal(uniform.checks.samples,false);
 assert.equal(uniform.checks.best,null);
 const invalid=await locateFramebuffer({fixture:{...frame(),rw:79},diagnostic:true});
 assert.equal(invalid.map,null);
 assert.equal(invalid.reason,'dimensions');
 assert.equal(invalid.checks.dimensions,false);
 assert.equal(invalid.checks.lengths,null);
 const wrongLength=await locateFramebuffer({fixture:{...frame(),data:new Uint8ClampedArray(0)},diagnostic:true});
 assert.equal(wrongLength.map,null);
 assert.equal(wrongLength.reason,'lengths');
 assert.equal(wrongLength.checks.lengths,false);
});

// Synthetic sparse mobile UI, no captured image bytes. Earlier broad stable
// sampling could not distinguish the unique ideal placement. Distinct local
// contrast evidence must improve the margin, never relax the rejection gate.
function sparseFrame({repeat=false,uniform=false,scale=1}={}){
 const rw=360,rh=640,tw=repeat?760:512,th=720;
 const data=new Uint8ClampedArray(rw*rh*4),pixels=new Uint8ClampedArray(tw*th*4);
 const rect=(l,t,r,b,c)=>{
   for(let y=t;y<b;y++)for(let x=l;x<r;x++)data.set([...c,255],(y*rw+x)*4);
 };
 rect(0,0,rw,rh,[247,249,250]);
 if(!uniform){
   rect(0,0,rw,30,[20,38,47]);
   rect(14,47,45,75,[12,98,120]);
   rect(15,91,157,101,[25,40,47]);rect(15,110,220,117,[54,60,67]);
   rect(12,143,348,386,[226,232,234]);
   rect(18,150,342,380,[255,255,255]);
   rect(26,158,174,168,[25,40,47]);
   rect(25,182,335,242,[246,231,211]);
   rect(31,191,53,211,[180,78,33]);
   rect(62,190,228,199,[50,37,29]);rect(62,208,295,216,[66,52,47]);
   rect(26,264,334,309,[12,98,120]);
   rect(83,282,260,291,[255,255,255]);
   rect(12,400,348,446,[20,38,47]);
   rect(17,403,343,443,[247,249,250]);
   rect(36,420,58,429,[12,98,120]);rect(71,418,231,430,[25,40,47]);
   rect(12,462,348,508,[20,38,47]);
   rect(17,465,343,505,[247,249,250]);
   rect(76,483,260,493,[25,40,47]);
 }
 const width=Math.round(rw*scale),height=Math.round(rh*scale);
 pixels.fill(18);
 for(const left of repeat?[16,tw-width-16]:[76])for(let y=0;y<height;y++)for(let x=0;x<width;x++){
  const i=(Math.min(rh-1,Math.round(y*rh/height))*rw+Math.min(rw-1,Math.round(x*rw/width)))*4;
  pixels.set(data.subarray(i,i+4),((y+40)*tw+left+x)*4);
 }
 return {data,pixels,rw,rh,tw,th};
}

test('sparse UI needs distinctive edge evidence; repeated and uniform remain rejected',async()=>{
 for(const scale of [1,.75]){
   const result=await locateFramebuffer({fixture:sparseFrame({scale}),diagnostic:true});
   const map=result.map;
   assert(map&&result.reason==='match'&&result.checks.edgeEvidence&&map.meanError<45&&map.margin>=12);
   const width=Math.round(360*scale),height=640*width/360;
   // The original material-distinct criterion uses opposite corners. Require
   // substantially smaller (<=3 px) geometric error for this sparse fixture.
   assert(Math.max(Math.abs(map.left-76),Math.abs(map.top-40),
     Math.abs(map.left+map.width-76-width),
     Math.abs(map.top+map.width*640/360-40-height))<=3);
 }
 const repeat=await locateFramebuffer({fixture:sparseFrame({repeat:true}),diagnostic:true});
 assert.equal(repeat.map,null);
 assert.equal(repeat.reason,'match-rejected');
 assert.equal(repeat.checks.margin,false);
 const uniform=await locateFramebuffer({fixture:sparseFrame({uniform:true}),diagnostic:true});
 assert.equal(uniform.map,null);
 assert.equal(uniform.reason,'distribution');
});

// Reduced-palette synthetic metre form: no screenshots or captured UI data.
// Both exact foreground/background and two distinctive foreground colours
// need independently distributed directional evidence to qualify.
function reducedFrame({secondColor=false,repeat=false,scale=1,pattern='form'}={}){
 const rw=360,rh=640,tw=repeat?760:512,th=720;
 const data=new Uint8ClampedArray(rw*rh*4),pixels=new Uint8ClampedArray(tw*th*4);
 const rect=(l,t,r,b,gray)=>{
   for(let y=t;y<b;y++)for(let x=l;x<r;x++)data.set([gray,gray,gray,255],(y*rw+x)*4);
 };
 rect(0,0,rw,rh,248);
 if(pattern==='form'){
   rect(0,0,rw,30,18);
   rect(13,46,45,77,18);rect(67,49,208,61,18);
   rect(18,96,201,105,18);rect(24,118,280,130,18);
   for(const [i,t] of [158,251,349].entries()){
     rect(14,t,346,t+64,18);rect(19,t+5,341,t+59,248);
     rect(31,t+17,126+i*29,t+29,18);
     rect(32,t+37,186-i*31,t+46,secondColor?86:18);
   }
   rect(14,439,346,485,18);rect(19,444,341,480,248);
   rect(29,453,54,473,18);rect(80,455,278,467,18);
   rect(15,515,345,556,secondColor?86:18);rect(96,529,249,542,248);
   rect(22,580,172,590,18);rect(205,601,316,613,18);
 }else if(pattern==='horizontal'){
   for(let y=0;y<rh;y+=64)rect(0,y+8,rw,Math.min(y+32,rh),18);
 }else if(pattern==='bands'){
   rect(0,0,180,rh,18);rect(180,0,rw,320,18);
 }else if(pattern==='periodic'){
   for(let y=0;y<rh;y+=40)for(let x=0;x<rw;x+=40)rect(x+8,y+8,Math.min(x+24,rw),Math.min(y+24,rh),18);
 }
 const width=Math.round(rw*scale),height=Math.round(rh*scale);
 pixels.fill(18);
 for(const left of repeat?[16,tw-width-16]:[76])for(let y=0;y<height;y++)for(let x=0;x<width;x++){
  const i=(Math.min(rh-1,Math.round(y*rh/height))*rw+Math.min(rw-1,Math.round(x*rw/width)))*4;
  pixels.set(data.subarray(i,i+4),((y+40)*tw+left+x)*4);
 }
 return {data,pixels,rw,rh,tw,th};
}

test('reduced palette requires independent distributed edge grids and unchanged match thresholds',async()=>{
 for(const secondColor of [false,true])for(const scale of [1,.75]){
   const result=await locateFramebuffer({fixture:reducedFrame({secondColor,scale}),diagnostic:true});
   const map=result.map;
   assert(map&&result.reason==='match'&&!result.checks.colors&&result.checks.reducedPalette&&
     result.checks.edgeGridA&&result.checks.edgeGridB&&map.meanError<45&&map.margin>=12);
   assert.equal(result.checks.singleDistinctive,!secondColor);
   const width=Math.round(360*scale),height=640*width/360;
   assert(Math.max(Math.abs(map.left-76),Math.abs(map.top-40),
     Math.abs(map.left+map.width-76-width),
     Math.abs(map.top+map.width*640/360-40-height))<=3);
 }
});

test('reduced palette rejects duplicate frames, periodic ambiguity, uniform and insufficient directional coverage',async()=>{
 for(const pattern of ['form','periodic']){
   const repeated=await locateFramebuffer({fixture:reducedFrame({repeat:true,pattern}),diagnostic:true});
   assert.equal(repeated.map,null);
   assert.equal(repeated.reason,'match-rejected');
   assert.equal(repeated.checks.margin,false);
 }
 for(const pattern of ['horizontal','bands','uniform']){
   const insufficient=await locateFramebuffer({fixture:reducedFrame({pattern}),diagnostic:true});
   assert.equal(insufficient.map,null);
   assert.equal(insufficient.reason,'distribution');
   if(pattern!=='uniform'){
     assert.equal(insufficient.checks.reducedPalette,true);
     assert(insufficient.checks.edgeGridA===false||insufficient.checks.edgeGridB===false);
   }
 }
});

test('unbounded periodic two-tone canvas cannot establish unique transform',async()=>{
 const fixture=reducedFrame({pattern:'periodic'});
 for(let y=0;y<fixture.th;y++)for(let x=0;x<fixture.tw;x++){
   const gx=x%40,gy=y%40;
   const shade=gx>=8&&gx<24&&gy>=8&&gy<24?18:248;
   fixture.pixels.set([shade,shade,shade,255],(y*fixture.tw+x)*4);
 }
 const result=await locateFramebuffer({fixture,diagnostic:true});
 assert.equal(result.map,null);
 assert.equal(result.reason,'match-rejected');
 assert.equal(result.checks.margin,false);
});
