import test from 'node:test';
import assert from 'node:assert/strict';
import {metreForm,orderedFields,exactField,fieldState,sameTarget,uniqueTarget,clickUntil} from '../../qa/mobile-331/browser-state.mjs';
const node=(props={})=>({kind:'label',text:'',desc:'',hint:'',l:10,t:0,r:200,b:30,enabled:true,focused:false,checked:false,pkg:'de.craftos.craftos_mobile',...props});
const form=()=>[node({text:'Aufmaß'}),node({text:'0,001 bis 999,999 m · max. 3 Nachkommastellen'}),...Array.from({length:3},(_,i)=>node({kind:'android.widget.EditText',t:100+i*50,b:140+i*50}))];
test('exact legacy identity needs complete aligned metre triplet',()=>{
 const nodes=form();
 assert(metreForm(nodes));
 assert.equal(exactField(nodes,'Breite'),nodes[3]);
 assert.equal(exactField(nodes.slice(0,4),'Breite'),null);
 nodes[4].l+=30;
 assert.equal(orderedFields(nodes),null);
 assert.equal(exactField(nodes,'Breite'),null);
});
test('native label identity rejects conflicting order and duplicates',()=>{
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
