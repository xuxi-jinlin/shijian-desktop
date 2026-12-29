'use strict';
const assert = require('node:assert/strict');
const fs = require('node:fs'), path = require('node:path'), vm = require('node:vm');
const parseDayPlan = require('../src/day-parser.js');
const rules = require('../src/plan-core.js');
const day='2026-12-17',at=hm=>rules.timeAt(day,hm),now=at('08:00');
const parts=s=>parseDayPlan(rules.readHeader(s,now).text);
const check=(s,policy='start',existing=[],t=now)=>rules.preview(parts(s),day,policy,existing,t);
const item=(s,policy='both',id=s)=>rules.makeItem(check(s,policy)[0],id);
for(const [input,date,body] of [
  ['明天的行程安排如下：\n上午九点开会','2026-12-18','上午九点开会'],
  ['明早8点吃饭，9点到10点开会','2026-12-18','早上8点吃饭，9点到10点开会'],
  ['今晚八点健身，九点看书',day,'晚上八点健身，九点看书'],
  ['后天计划：10点上课','2026-12-19','10点上课'],
  ['今天 8:00 上班',day,'8:00 上班'],
  ['今日行程：中午12点午餐',day,'中午12点午餐'],
  ['我明天的安排是，9点看书','2026-12-18','9点看书'],
  ['请帮我安排今天的行程：9点看书',day,'9点看书'],
  ['2028年2月29日 11:00 开会','2028-02-29','11:00 开会'],
  ['2027-1-3\n14点出发','2027-01-03','14点出发'],
  ['12月19号 8点回家','2026-12-19','8点回家'],
  ['09:00 开会，10:00 早餐','','09:00 开会，10:00 早餐']
]){
  const h=rules.readHeader(input,now);
  assert.equal(h.date,date,input);assert.equal(h.text,body,input);
}
assert.ok(rules.readHeader('2027年2月29日 9点看书',now).error);
assert.equal(rules.dayAt(1,new Date(2026,11,31,23,59)),'2027-01-01');
assert.equal(rules.hhmm('14:9'),'14:09');
assert.equal(rules.hhmm('０９：０５'),'09:05');
assert.equal(rules.hhmm('945'),'09:45');
assert.equal(rules.hhmm('1230'),'12:30');
assert.equal(rules.hhmm('24:00'),'');
assert.equal(rules.hhmm('24:00',true),'24:00');
assert.equal(rules.hhmm('24:01',true),'');
assert.equal(at('24:00'),new Date(2026,11,18).getTime());
assert.ok(Number.isNaN(rules.timeAt('2026-02-30','09:00')));
const schedule='上午九点到十点写报告，十点到十点半开会；下午两点回访\n17:30 发日报';
for(const [policy,targets] of [
  ['start',['09:00','10:00','14:00','17:30']],
  ['both',['09:00','10:00','14:00','17:30']],
  ['end',['10:00','10:30','14:00','17:30']]
]){
  const r=check(schedule,policy);
  assert.deepEqual(r.map(x=>x.dueAt),targets.map(at));
  assert.ok(r.every(x=>x.checked&&!x.level));
  assert.equal(r[0].both,policy==='both');assert.equal(r[2].both,false);
}
assert.equal(check('9点到10点工作','start',[],at('09:01'))[0].level,'off');
assert.equal(check('9点到10点工作','both',[],at('09:01'))[0].phase,'end');
assert.equal(check('9点到10点工作','end',[],at('10:00'))[0].level,'off');
assert.equal(check('9点喝水','both',[],at('09:00'))[0].level,'off');
assert.equal(check('23:10-24:00 锻炼','end')[0].dueAt,at('24:00'));
for(const s of ['10:00-10:00 午饭','20:00-12:00 午饭','开会','09:00','9:65 开会','25:30 睡觉']){
  assert.equal(check(s)[0].level,'bad',s);
}
const dups=check('9:00 回 信；09:00回信；9:00-10:00 沟通；10点开会；9点半回电');
assert.deepEqual(dups.map(r=>r.level),['warn','off','warn','','warn']);
assert.equal(dups[1].checked,false);
assert.equal(check('9:00 写作','start',[item('09:00 写作')])[0].level,'off');
assert.equal(check('9:30 写作','start',[item('09:00-10:00 发货')])[0].level,'warn');
const rows=parts('09:00-10:00 写作，9:30 起身');
rows[0].wanted=false;
assert.deepEqual(rules.preview(rows,day,'start',[],now).map(x=>[x.level,x.checked]),[['',false],['',true]]);
const shifted=item('9:00-10:00 交稿');
rules.shift(shifted,4567890);
assert.equal(shifted.dueAt,at('09:00')+4567890);
assert.equal(shifted.plan.start,shifted.dueAt);assert.equal(shifted.plan.end,at('10:00')+4567890);
assert.equal(check('9:00-10:00 交稿','both',[shifted])[0].level,'off');
rules.acknowledge(shifted,shifted.dueAt);
assert.equal(shifted.status,'running');assert.equal(shifted.dueAt,shifted.plan.end);
assert.equal(shifted.plan.phase,'end');
rules.acknowledge(shifted,shifted.dueAt);
assert.equal(shifted.status,'done');
for(const s of ['9点喝水','09:00-10:00 接待']){
  const once=item(s,'start');rules.acknowledge(once,once.dueAt);assert.equal(once.status,'done');
}
const late=item('9点到10点核对合同');
rules.acknowledge(late,at('11:00'));assert.equal(late.status,'done');
const script=fs.readFileSync(path.join(__dirname,'../src/plan.js'),'utf8');
let t=at('10:00'),dialog,desktop,ringCount=0,commits=0;
const ctx={parseDayPlan,dayRules:rules,state:{items:[]},selectedDue:'',
  Date:class extends Date{static now(){return t;}},
  atTime:n=>new Date(n).toTimeString().slice(0,5),dayKey:d=>d.toDateString(),minutes:n=>n*60000,
  closeDialog(){dialog=null;},commit(){commits++;},ring(){ringCount++;},
  openDialog(kind,title,message,actions){dialog={kind,title,message,actions};},
  showDesktopMessage(info,message){desktop={info,message};}};
vm.createContext(ctx);
vm.runInContext(script,ctx);
for(const s of ['周报 30 分钟','明早 9 点开会','打完游戏提醒我交作业','20分钟后提醒我喝水','下午3点给客户回电话','专注1小时20分钟']){
  assert.equal(ctx.looksLikePlan(s),false,s);
}
for(const s of [schedule,'14:00-15:00 回访客户','上午九点开会，下午二点拜访客户','明天9点写报告，10点开会']){
  assert.ok(ctx.looksLikePlan(s),s);
}
// New activity first reproduces the order after unshift. Its due time changes on acknowledgment.
const starting=item('10:00-11:30 团队交流'), ending=item('9点到10点完成草稿');
rules.acknowledge(ending,at('09:03'));
const point=item('10:00 交接'), other=item('11:15 午休');
ctx.state.items=[starting,ending,point,other];
ctx.notifyPlan(ctx.state.items.slice(0,3));
assert.equal(dialog.kind,'alert');assert.equal(dialog.actions.length,1);
assert.match(dialog.message,/^结束 · 完成草稿\n开始 · 团队交流\n提醒 · 交接/);
assert.equal(desktop.message,dialog.message);assert.equal(ringCount,1);
dialog.actions[0][2]();
assert.equal(commits,1);
assert.equal(starting.dueAt,at('11:30'));assert.equal(starting.plan.phase,'end');
assert.equal(ending.status,'done');assert.equal(point.status,'done');
assert.equal(other.status,'running');
const snooze=item('10:00-11:00 编程');ctx.state.items=[snooze];
ctx.notifyPlan([snooze]);assert.equal(dialog.actions.length,2);dialog.actions[0][2]();
assert.equal(snooze.dueAt,at('10:05'));assert.ok(snooze.snoozed);
t=snooze.dueAt;ctx.notifyPlan([snooze]);dialog.actions.at(-1)[2]();
assert.equal(snooze.snoozed,undefined);assert.equal(snooze.dueAt,at('11:00'));
const short=item('10:05-10:07 站起身');ctx.state.items=[short];
ctx.notifyPlan([short]);assert.equal(dialog.actions.length,1);
const countBefore=ringCount;
ctx.notifyPlan([short]);assert.equal(ringCount,countBefore);
t=at('10:07');
const next=item('10:07-10:30 准备演示');
ctx.state.items=[short,next];
ctx.notifyPlan([short,next]);assert.equal(ringCount,countBefore+1);
assert.equal(dialog.message,'结束 · 站起身\n开始 · 准备演示');
dialog.actions.at(-1)[2]();
assert.equal(short.status,'done');
assert.equal(next.plan.phase,'end');
assert.equal(next.dueAt,at('10:30'));
console.log('PASS: plan dates, policies, validation, overlap, duplicates, rescheduling, grouped alerts, snooze and command routing.');
