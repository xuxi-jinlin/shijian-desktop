'use strict';
const assert=require('node:assert/strict');
const backup=require('../src/backup.js');
const rules=require('../src/plan-core.js');
const now=new Date(2026,11,17,10,10,10).getTime();
const plan=rules.makeItem(rules.preview([{start:'14:00',end:'15:00',title:'面谈'}],'2026-12-17','both',[],now)[0],'p-0');
const state={items:[
  plan,
  {title:'演练',id:'t1',status:'running',kind:'timer',dueAt:now+1000,durationMs:300000,snoozed:true},
  {title:'暂停',id:'t2',status:'paused',kind:'timer',dueAt:now-1000,durationMs:900000,left:15000},
  {title:'已完成',id:'d',status:'done',kind:'alarm',dueAt:now-2000,doneAt:now-1000},
  {title:'测试项',id:'demo',kind:'timer',durationMs:5000,dueAt:now+5000,status:'running',demo:true}
],activity:{name:'打游戏',title:'发报告',started:now-14000,id:'activity',auto:true,held:['t1','demo']},
  sound:false,desktop:true,focus:'t1',pet:{name:'小铃',enabled:true},preset:35};
const decoded=backup.decode(backup.encode(state,now));
assert.deepEqual(decoded.items,state.items.slice(0,4));
assert.equal(decoded.activity.auto,false);
assert.deepEqual(decoded.activity.held,['t1']);
assert.equal(decoded.focus,'t1');assert.equal(decoded.preset,35);
assert.equal(decoded.sound,false);assert.equal(decoded.desktop,undefined);
assert.deepEqual(decoded.pet,state.pet);
const initial=backup.prepare(decoded,{items:[]},now+2000);
assert.equal(initial.fresh,true);assert.equal(initial.overdue,0);
assert.equal(backup.prepare(decoded,state).items.length,0);
const partly=backup.prepare(decoded,{items:[plan]},now+2000);
assert.equal(partly.items.length,3);assert.equal(partly.skipped,1);
assert.equal(partly.fresh,false);assert.equal(decoded.items.length,4);
assert.throws(()=>backup.prepare(decoded,{items:[],activity:{id:'other'}}));
for (const input of ['{}','foo','null','"X"',backup.encode({...state,items:[plan,plan]}),backup.encode({...state,items:[{...plan,plan:{}}]}),backup.encode({...state,items:[{...plan,dueAt:null}]}),backup.encode({...state,items:[{...plan,id:'"><script>'}]}),backup.encode({...state,items:[{...plan,status:'paused'}]})]){
  assert.throws(()=>backup.decode(input),input.slice(0,60));
}
assert.equal(backup.prepare({...decoded,activity:null},{items:[]},now+2000).overdue,1);
const html=require('fs').readFileSync(require('path').join(__dirname,'../时笺办公提醒.html'),'utf8');
assert.ok(!html.includes('PET_REFERENCE')&&!html.includes('PET_SPRITES')&&!html.includes('<!--LAKE-->'));
assert.ok(html.includes('data:image/png;base64,')&&html.includes('id="sj-pet-cover"') && !html.includes('pet-reference.jpg'));
const ids=[...html.matchAll(/ id="(sj-[^"]+)"/g)].map(m=>m[1]);
assert.equal(new Set(ids).size,ids.length);
new Function(html.split('<script>')[1].split('</script>')[0]);
console.log('PASS: offline HTML, backup, restore, validation, history, merge, paused timers, held activity, duplicate and overdue reminders.');
