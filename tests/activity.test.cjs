'use strict';
// Project tests use a fake clock and synthetic capture tracks. No user windows are accessed.
const fs=require('node:fs'),vm=require('node:vm'),path=require('node:path');
const assert=require('node:assert/strict');
const code=fs.readFileSync(path.join(__dirname,'../src/activity.js'),'utf8');
class Track extends EventTarget {
  constructor(type){super();this.type=type;this.readyState='live';}
  getSettings(){return {displaySurface:this.type};}
  stop(){this.readyState='ended';this.stopped=true;}
  emit(evt){this.dispatchEvent(new Event(evt));}
}
let now=Date.now(),type='window',lastTrack,options,renderCount=0;
const first=now+6000, second=now+120000;
const nodes={},$=id=>nodes[id]??={value:'',hidden:false,disabled:false,checked:false};
const state={items:[
  {id:'b',title:'回访客户',dueAt:second,kind:'alarm',status:'running'},
  {id:'a',title:'写周报',dueAt:first,kind:'timer',status:'running',durationMs:6000},
  {id:'p',title:'已手动暂停',dueAt:first,kind:'timer',status:'paused',left:700},
  {id:'d',title:'已完成',dueAt:first-50000,kind:'timer',status:'done'}
]};
const ctx={
  dayRules:require('../src/plan-core.js'),
  state,mode:'after',historyOpen:false,dialog:'',embedded:false,winHost:false,console,
  window:{isSecureContext:true,addEventListener(){}},document:{},
  navigator:{mediaDevices:{async getDisplayMedia(opts){
    options=opts;
    if(type==='reject')throw Object.assign(new Error('denied'),{name:'NotAllowedError'});
    const track=lastTrack=new Track(type);
    return {getTracks:()=>[track],getVideoTracks:()=>[track]};
  }}},
  $,all:()=>[],on:()=>{},setMode(m){ctx.mode=m;},setText(n,t){n.text=t;},buttonLabel(){},
  closeDialog(){ctx.dialog='';},toast(){},unlockAudio(){},render(){},commit(){renderCount++;},
  Date:{now:()=>now}
};
vm.createContext(ctx);
vm.runInContext(code+'\nthis.api={startActivity,finishActivity,canHold,held,heldTasks,initActivity,storedActivity,stopWatching,reconnectWindow,setWatch:v=>watchMode=v};',ctx);
const api=ctx.api;
api.initActivity();
function enter(title='',hold=true,auto=true) {
  ctx.mode='after';$('activity-name').value='打游戏';$('followup').value=title;
  $('hold').checked=hold;api.setWatch(auto?'auto':'manual');
}
async function run() {
  for(const invalid of ['reject','monitor',undefined]){
    enter();type=invalid;
    await api.startActivity();
    assert.ok(!state.activity);assert.equal(renderCount,0);assert.equal(state.items[1].dueAt,first);
    if(invalid!=='reject')assert.equal(lastTrack.stopped,true);
  }
  enter();type='window';await api.startActivity();
  assert.equal(options.audio,false);
  assert.equal(options.monitorTypeSurfaces,'exclude');
  assert.equal(JSON.stringify(state.activity.held),'["b","a"]');
  assert.equal(api.heldTasks()[0].title,'写周报');
  assert.ok(api.held(state.items[0]));assert.ok(!api.held(state.items[2]));
  const id=state.activity.id;
  now+=46*60000;
  lastTrack.emit('mute'); assert.equal(state.activity.id,id);
  lastTrack.emit('unmute'); assert.equal(state.activity.id,id);
  const extra={id:'late',dueAt:now+50000,status:'running',title:'刚新增的'};
  state.items.push(extra);
  lastTrack.emit('ended');assert.equal(state.activity,null);
  assert.equal(state.items[0].title,'接下来先做 · 写周报');
  assert.equal(state.items[0].report.schedule.length,2);
  assert.equal(state.items[0].report.schedule[1].dueAt,now+120000);
  assert.equal(state.items[1].dueAt,now+120000);
  assert.equal(state.items[2].dueAt,now+6000);
  assert.equal(state.items[3].left,700);
  assert.equal(state.items[4].dueAt,first-50000);
  assert.equal(extra.dueAt,now+50000);
  assert.equal(renderCount,2);
  assert.ok(lastTrack.stopped);
  lastTrack.emit('ended');assert.equal(renderCount,2);
  state.items.shift();
  const dates=state.items.map(t=>t.dueAt);
  enter('喝水',false,false);await api.startActivity();
  assert.equal(state.activity.held.length,0);now+=1000;
  api.finishActivity();assert.equal(state.items.shift().title,'喝水');
  assert.deepEqual(state.items.map(t=>t.dueAt),dates);
  type='browser';enter('发邮件',true);await api.startActivity();
  const oldTrack=lastTrack;
  api.stopWatching();state.activity=api.storedActivity(JSON.parse(JSON.stringify(state.activity)));
  await api.reconnectWindow();
  assert.ok(lastTrack!==oldTrack && oldTrack.stopped);
  oldTrack.emit('ended');assert.ok(state.activity);
  api.finishActivity(true);assert.equal(state.activity,null);
  assert.deepEqual(state.items.map(t=>t.dueAt),dates);
  assert.ok(lastTrack.stopped);
  type='window';enter('填表',true);await api.startActivity();
  now+=5000;
  api.finishActivity();
  const result=state.items.shift();
  assert.equal(result.title,'填表');assert.equal(result.report.summaryOnly,false);
  assert.equal(result.report.schedule.length,3);
  assert.equal(state.items[1].dueAt,dates[1]+5000);
  const initial=now+600000;
  const planned={id:'range',kind:'alarm',title:'核对合同',status:'running',dueAt:initial,
    plan:{start:initial,end:initial+3600000,phase:'start',both:true}};
  state.items.push(planned);
  enter('',true,false);await api.startActivity();
  assert.ok(api.held(planned));
  now+=2789000;
  api.finishActivity();
  assert.equal(planned.dueAt,initial+2789000);
  assert.equal(planned.plan.start,planned.dueAt);
  assert.equal(planned.plan.end,initial+3600000+2789000);
  assert.ok(state.items[0].report.schedule.some(t=>t.title===planned.title && t.dueAt===planned.dueAt));
  ctx.dayRules.acknowledge(planned,planned.dueAt);
  assert.equal(planned.dueAt,planned.plan.end);
  assert.equal(planned.plan.phase,'end');
  console.log('PASS: grant/deny/filter, mute vs ended, exact shifts, task order, manual end, retry, reload, cancel, one-shot, combined reminders.');
}
run().catch(e=>{console.error(e);process.exitCode=1;});
