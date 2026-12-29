'use strict';
// Run the production pet, dialog, snooze, and agenda handlers in memory.
// No browser permissions, actual alarms, local storage, or screen capture.
const fs=require('node:fs'), path=require('node:path'), vm=require('node:vm');
const assert=require('node:assert/strict');
const read=file=>fs.readFileSync(path.join(__dirname,'../src',file),'utf8');
class Element {
  constructor(tag='div') {
    this.tag=tag;this.children=[];this.attrs={};this.dataset={};
    this.textContent='';this.hidden=false;this.disabled=false;
  }
  append(...nodes) {for(const node of nodes){this.children.push(node);node.parentNode=this;}}
  appendChild(node) {this.append(node);return node;}
  replaceChildren(...nodes) {this.children.forEach(n=>{n.parentNode=null;});this.children=[];this.append(...nodes);}
  setAttribute(k,v){this.attrs[k]=v;}
  removeAttribute(k){delete this.attrs[k];}
  toggleAttribute(k,v){if(v)this.setAttribute(k,'');else this.removeAttribute(k);}
  get firstElementChild(){return this.children[0];}
  get lastElementChild(){return this.children.at(-1);}
  querySelector(selector){return this.children.find(el=>el.tag===selector||'.'+el.className===selector);}
  click(){if(!this.disabled)this.onclick?.();}
  focus(){}
  getBoundingClientRect(){return {top:0,bottom:20};}
}
const makeDocument=()=>({createElement:tag=>new Element(tag),body:new Element('body'),
  head:new Element('head'),documentElement:{},getElementById:()=>({textContent:'/* bundled styles */'})});
const nodes={}, $=key=>nodes[key]??=new Element();
$('plan').hidden=$('pet-home').hidden=$('agenda-summary').hidden=true;
const sprite=new Element('span');sprite.className='sj-pet-sprite';$('pet-touch').append(sprite);
const root=new Element(),layout=new Element();layout.className='sj-layout';root.append(layout);
let now=new Date(2026,11,17,9).getTime(),commits=0,saves=0,closed=0,dispose;
const minutes=n=>n*60000;
const state={items:[],activity:null,pet:null,sound:false};
const held=t=>!!state.activity?.held.includes(t.id);
const ctx=vm.createContext({
  state,$,root,document:makeDocument(),window:{innerHeight:800},embedded:false,
  Date:class extends Date{static now(){return now;}},minutes,
  selectedDue:'',dialog:'',historyOpen:false,returnFocus:null,dayRules:require('../src/plan-core.js'),
  held,heldTasks:()=>state.items.filter(held),icon:()=>'',toast(){},
  setText:(node,text)=>{node.textContent=String(text);},on:(id,fn)=>{$(id).onclick=fn;},
  asClock:ms=>new Date(ms).toISOString().slice(14,19),asDuration:ms=>ms/1000+' 秒',
  remaining:(t,at)=>Math.max(0,t.dueAt-at),
  dayKey:d=>d.toDateString(),atTime:ms=>'今天 '+new Date(ms).toTimeString().slice(0,5),
  save(){saves++;},commit(){commits++;ctx.drawPet();},
  complete(t){t.status='done';ctx.commit();},
  createPetWindow({mount}){return {
    isOpen:()=>!!dispose,available:()=>true,
    toggle(){dispose=mount({document:makeDocument()});},
    close(){if(dispose){dispose();dispose=null;closed++;}}
  }}
});
const section=(file,start,end)=>{
  const text=read(file),a=text.indexOf(start),b=text.indexOf(end,a);
  assert.ok(a>=0 && b>a,'Missing '+start+' in '+file);return text.slice(a,b);
};
const run=code=>vm.runInContext(code,ctx);
run(read('notifications.js'));
run(read('plan.js'));
run(read('pet.js'));
run(section('activity.js','function showReport(','function initActivity('));
run(section('app.js','function closeDialog(','function confirmRemoval('));
state.pet=ctx.petPrefs();
assert.equal(state.pet.name,'小铃');assert.equal(state.pet.enabled,true);
assert.equal(ctx.petPrefs({name:'  '}).name,'小铃');
assert.equal(ctx.petPrefs({name:'  铃铃  '}).name,'铃铃');
assert.equal(ctx.petPrefs({enabled:false}).enabled,false);
ctx.initPet();ctx.drawPet();
assert.equal($('pet-home').hidden,false);assert.equal(sprite.dataset.pose,'idle');
$('pet-touch').click();assert.equal(sprite.dataset.pose,'wave');
now+=3000;ctx.drawPet();assert.equal(sprite.dataset.pose,'idle');
const timer={title:'整理材料',id:'timer',kind:'timer',status:'paused',left:minutes(3),dueAt:now};
state.items=[timer];ctx.drawPet();
assert.equal(sprite.dataset.pose,'sleep');assert.match(ctx.petSituation(now).detail,/03:00/);
const future={title:'开会',id:'alarm',kind:'alarm',status:'running',dueAt:now+minutes(7)};
state.items.unshift(future,{id:'old',status:'done',dueAt:now-1});
assert.equal(ctx.petNext(state.items,held),future);
state.activity={name:'打游戏',started:now-minutes(2),held:['alarm']};
assert.equal(ctx.petNext(state.items,held),null);
const during=ctx.petSituation(now);
assert.equal(during.pose,'idle','an active session overrides an unrelated paused timer');
assert.equal(during.title,'打游戏');assert.match(during.detail,/02:00/);assert.match(during.say,/暂停/);
state.activity=null;
$('pet-settings').click();$('pet-window').click();
const mini=run('petMini');
assert.equal(mini.title.textContent,'开会');assert.equal(mini.actions.children.length,0);
const [preview]=$('dialog-actions').children;
preview.click();assert.equal(mini.sprite.dataset.pose,'ring');
assert.match(mini.heading.textContent,/时间到/);assert.equal(mini.actions.children.length,2);
mini.actions.lastElementChild.click();assert.equal(ctx.dialog,'');assert.equal(commits,0);
assert.equal(state.items.length,3);assert.equal(mini.actions.children.length,0);
timer.status='running';timer.durationMs=5000;timer.dueAt=now;
ctx.notify(timer);
assert.equal(mini.sprite.dataset.pose,'ring');assert.equal(mini.title.textContent,timer.title);
assert.equal(mini.actions.children.length,2);assert.equal(mini.touch.disabled,true);
const stale=mini.actions.lastElementChild;
mini.actions.firstElementChild.click();
assert.equal(timer.snoozed,true);assert.equal(timer.dueAt,now+minutes(5));
assert.equal(state.focus,timer.id);assert.equal(commits,1);assert.match($('pet-says').textContent,/一会儿/);
now=timer.dueAt;ctx.notify(timer);assert.match(mini.heading.textContent,/再提醒/);
stale.click();assert.equal(commits,1,'detached button must not resolve a later alert');
mini.actions.lastElementChild.click();assert.equal(timer.status,'done');assert.equal(commits,2);
const report={id:'end',kind:'alarm',status:'running',title:'交周报',dueAt:now,
  report:{name:'打游戏',elapsed:minutes(2),schedule:[future]}};
state.items.unshift(report);ctx.notify(report);ctx.drawPet();
assert.match(mini.detail.textContent,/已顺延的安排/);assert.equal(mini.title.textContent,report.title);
mini.actions.lastElementChild.click();
const emptyReport={id:'empty',kind:'alarm',status:'running',title:'当前没有待办安排',dueAt:now,
  report:{name:'打游戏',elapsed:minutes(2),summaryOnly:true,schedule:[]}};
state.items.unshift(emptyReport);ctx.notify(emptyReport);
assert.equal($('pet-call').textContent,'活动结束啦！');
assert.equal(mini.title.textContent,emptyReport.title);assert.equal(mini.actions.children.length,1);
mini.actions.firstElementChild.click();
const slot=(id,phase)=>({id,title:id,status:'running',kind:'alarm',dueAt:now,
  plan:{phase,both:true,start:phase==='end'?now-minutes(15):now,end:phase==='end'?now:now+minutes(30)}});
const first=slot('开会','end'),next=slot('写会议纪要','start');
state.items.unshift(first,next);
ctx.notifyPlan([first]);const prior=mini.actions.lastElementChild;
assert.match(mini.heading.textContent,/到时间/);
ctx.notifyPlan([first,next]);
assert.match(mini.heading.textContent,/行程/);
assert.match(mini.detail.textContent,/结束 · 开会\n开始 · 写会议纪要/);
assert.equal(mini.actions.children.length,1);
prior.click();assert.equal(first.status,'running');
mini.actions.firstElementChild.click();
assert.equal(first.status,'done');assert.equal(next.plan.phase,'end');assert.equal(next.dueAt,next.plan.end);
assert.equal(mini.actions.children.length,0);assert.equal(mini.touch.disabled,false);
ctx.petSettings();$('pet-enable').click();
assert.equal(closed,1);assert.equal(run('petMini'),null);
assert.equal($('pet-home').hidden,true);assert.equal($('pet-window').disabled,true);
assert.equal($('dialog-actions').firstElementChild.disabled,true);
assert.equal(saves,1);assert.equal(ctx.petNotification().title,'时笺 · 时间到了');
ctx.closeDialog();now=future.dueAt;ctx.notify(future);
assert.equal($('pet-scene').hidden,true);assert.equal($('dialog-symbol').hidden,false);
assert.equal($('dialog-title').textContent,future.title);
$('dialog-actions').lastElementChild.click();assert.equal(future.status,'done');
console.log('PASS: pet states, countdown, activity, preview, snooze, joined plan alerts, PiP controls, stale buttons and disabled fallback.');
