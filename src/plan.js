let dayDraft=[], dayHeader=null, dayFeedback='', lastDayCheck='', batchFromCommand='';
const planVisible=()=>!$('plan').hidden;
const planSample=[
  '09:00–10:30  撰写项目方案',
  '10:30–11:00  部门例会',
  '11:15  给供应商回电话',
  '下午两点到三点半  拜访客户',
  '16:00–17:00  核对本月报表',
  '17:30  提交日报'
].join('\n');
function looksLikePlan(raw) {
  if(!raw) return false;
  if(!/[点时:：~～—–至到\-]/.test(raw)) return false;
  const body=dayRules.readHeader(raw).text;
  const parsed=parseDayPlan(body);
  return parsed.some(r=>r.start&&r.end) || parsed.filter(r=>r.start).length>=2;
}
function changePlanDay(day) {
  $('plan-day').value=day;
  refreshPlan();
}
function openPlan(text='',fromCommand=false) {
  if (picking || dialog) return;
  if (text && $('plan-input').value.trim() && text.trim()!==$('plan-input').value.trim()) {
    openDialog('replacePlan','替换未添加的行程？','整天行程里还有草稿。已设置的提醒不会受到影响。',[
      ['保留原稿','secondary',()=>{closeDialog();openPlan();}],
      ['替换草稿','primary',()=>{closeDialog();clearDraft();openPlan(text,fromCommand);}]
    ]);
    return;
  }
  $('plan').hidden=false;
  root.querySelector('.sj-hero').hidden=true;
  root.querySelector('.sj-columns').hidden=true;
  if(!dayDraft.length && !$('plan-input').value)$('plan-day').value=dayRules.dayAt(0);
  if(text){
    batchFromCommand=fromCommand?text:'';
    if($('plan-input').value!==text) {
      $('plan-input').value=text;parseDraft();
    }
  }
  refreshPlan();
  $('plan').scrollIntoView({block:'nearest'});
  $('plan-input').focus({preventScroll:true});
}
function leavePlan() {
  $('plan').hidden=true;
  root.querySelector('.sj-hero').hidden=false;
  root.querySelector('.sj-columns').hidden=false;
  $('open-plan').focus({preventScroll:true});
  root.scrollIntoView({block:'start'});
}
function clearDraft() {
  dayDraft=[]; dayHeader=null; batchFromCommand='';dayFeedback='';lastDayCheck='';
  $('plan-input').value='';$('day-items').replaceChildren();
}
function parseDraft() {
  const source=$('plan-input').value;
  const header=dayRules.readHeader(source);
  if(header.date && (!dayHeader || dayHeader.date!==header.date || header.label!==dayHeader.label)) {
    $('plan-day').value=header.date;
  }
  dayHeader=header;
  const old=new Map();
  for(const r of dayDraft) {
    const queue=old.get(r.raw)||[];queue.push(r);old.set(r.raw,queue);
  }
  dayDraft=header.error?[]:parseDayPlan(header.text).map(r=>{
    const prev=old.get(r.raw)?.shift();
    if(!prev)return {...r,wanted:true};
    // A change earlier in the text can change whether “三点” means 03:00 or 15:00.
    for(const field of prev.edited||[])r[field]=prev[field];
    if(prev.edited?.size)r.error=prev.error;
    return {...r,edited:prev.edited,wanted:prev.wanted};
  });
  dayFeedback='';
  renderDayEditors();
}
function renderDayEditors() {
  const list=$('day-items');list.replaceChildren();
  const fragment=document.createDocumentFragment();
  dayDraft.forEach((row,i)=>fragment.append(dayEditor(row,i)));
  list.append(fragment);
  refreshPlan();
}
function dayEditor(row,index) {
  const wrap=document.createElement('div');wrap.className='sj-day-row';
  const grid=document.createElement('div');grid.className='sj-day-grid';
  const warning=document.createElement('p');warning.id='sj-day-msg-'+index;
  const prefix='第 '+(index+1)+' 项';
  const choice=document.createElement('input');
  choice.type='checkbox';choice.setAttribute('aria-label','选择'+prefix);
  choice.onchange=()=>{row.wanted=choice.checked;dayFeedback='';refreshPlan();};
  grid.append(choice);
  const inputs={};
  for(const [name,label,hint] of [['start','开始时间','09:00'],['end','结束时间','可选'],['title','事项','填写事项']]) {
    if(name==='end'){
      const dash=document.createElement('span');dash.className='sj-dash';dash.textContent='–';grid.append(dash);
    }
    const cell=document.createElement('input');
    cell.type='text';cell.className='sj-day-cell';cell.autocomplete='off';
    cell.placeholder=hint;cell.value=row[name];cell.spellcheck=false;
    cell.setAttribute('aria-label',prefix+label);cell.setAttribute('aria-describedby',warning.id);
    if(name!=='title') cell.maxLength=5;
    cell.oninput=()=>{
      row[name]=cell.value;
      (row.edited??=new Set()).add(name);
      if(!row.error || !row.error.includes('结束时间') || name==='end')row.error='';
      dayFeedback='';refreshPlan();
    };
    cell.onblur=()=>{
      if(name==='title')return;
      const normalized=dayRules.hhmm(cell.value,name==='end');
      if(normalized){cell.value=row[name]=normalized;refreshPlan();}
    };
    inputs[name]=cell;grid.append(cell);
  }
  row.nodes={wrap,choice,inputs,warning};
  wrap.append(grid,warning);return wrap;
}
function getReview() {
  return dayRules.preview(dayDraft,$('plan-day').value,$('plan-policy').value,state.items);
}
function selectionStamp(list) {
  return JSON.stringify(list.filter(r=>r.checked).map(r=>[r.key,r.dueAt,r.both,r.level]));
}
function refreshPlan() {
  if(!planVisible())return;
  const day=$('plan-day').value, today=dayRules.dayAt(0);
  $('plan-day').min=today;
  for(const b of all('[data-offset]')) b.setAttribute('aria-pressed',String(day===dayRules.dayAt(+b.dataset.offset)));
  const override=!!dayHeader?.date && dayHeader.date!==day;
  const note=override?'原文日期为 '+dayHeader.date+'，将按上方选择的日期添加。':
    dayHeader?.date?'已从文字识别日期 '+dayHeader.date+'。':'';
  $('plan-source-note').hidden=!note;setText($('plan-source-note'),note);
  $('plan-sample').hidden=!!$('plan-input').value.trim();
  $('plan-empty').hidden=!!dayDraft.length;
  $('plan-rows').hidden=$('review-hint').hidden=!dayDraft.length;
  setText($('plan-count'),dayDraft.length);
  const review=getReview(),checked=review.filter(r=>r.checked);
  lastDayCheck=selectionStamp(review);
  for(let i=0;i<review.length;i++) {
    const result=review[i], ui=dayDraft[i].nodes;
    ui.wrap.dataset.level=result.level;
    ui.choice.disabled=!result.valid;ui.choice.checked=result.checked;
    for(const [name,cell] of Object.entries(ui.inputs)) cell.setAttribute('aria-invalid',String(name===result.field));
    setText(ui.warning,result.message);ui.warning.hidden=!result.message;
  }
  const errors=review.filter(r=>r.level==='bad').length;
  const conflicts=review.filter(r=>r.level==='warn').length;
  const unavailable=review.filter(r=>r.level==='off').length;
  const active=review.filter(r=>r.valid).length;
  const allItems=$('plan-all');
  allItems.disabled=!active;
  allItems.checked=!!active && active===checked.length;
  allItems.indeterminate=!!checked.length && checked.length<active;
  const stats=['已选 '+checked.length+' / '+review.length+' 项'];
  if(errors)stats.push(errors+' 项待修正');
  if(unavailable)stats.push(unavailable+' 项已略过');
  if(conflicts)stats.push(conflicts+' 项时间重叠，仍可添加');
  setText($('plan-stats'),review.length?stats.join('  ·  '):'输入一整天的行程，核对后一次添加。');
  const error=dayHeader?.error||(!day?'请选择行程日期。':day<today?'日期已过，请选择今天或以后的日期。':dayFeedback);
  $('plan-alert').hidden=!error;setText($('plan-alert'),error);
  const saveBtn=$('plan-save');
  saveBtn.disabled=!checked.length || !day || day<today || !!dayHeader?.error;
  buttonLabel(saveBtn,'plus',checked.length?'确认添加 '+checked.length+' 项':'确认添加');
}
function savePlan() {
  if (!planVisible() || dialog || $('plan-save').disabled) return;
  const review=getReview();
  if (selectionStamp(review)!==lastDayCheck) {
    dayFeedback='时间或已有安排发生变化，请重新核对。';refreshPlan();return;
  }
  const selected=review.filter(r=>r.checked);
  if(!selected.length || dayHeader?.error || $('plan-day').value<dayRules.dayAt(0))return refreshPlan();
  const created=selected.map(r=>dayRules.makeItem(r,activityKey()));
  state.items.unshift(...created);
  historyOpen=false;
  unlockAudio();
  if(batchFromCommand && $('cmd').value.trim()===batchFromCommand) {
    $('cmd').value='';$('error').hidden=true;$('result').style.color='';previewCommand();
  }
  // Keep excluded lines in the editor so a typo never costs the user an appointment.
  const rest=dayDraft.filter((r,i)=>!review[i].checked);
  const previousDay=$('plan-day').value;
  clearDraft();
  if(rest.length) {
    dayDraft=rest.map(r=>({...r,wanted:true,edited:new Set(['start','end','title'])}));
    $('plan-input').value=rest.map(r=>r.raw).join('\n');
    $('plan-day').value=previousDay;
    renderDayEditors();
  }
  leavePlan();
  commit();
  toast('已添加 '+created.length+' 项行程'+(rest.length?'，其余 '+rest.length+' 项已保留在草稿中':''));
}
function initPlan() {
  on('open-plan',()=>openPlan());
  on('plan-back',leavePlan);
  on('plan-save',savePlan);
  on('plan-sample',()=>{
    $('plan-day').value=dayRules.dayAt(1);
    $('plan-input').value=planSample;
    parseDraft();
  });
  $('plan-input').addEventListener('input',parseDraft);
  $('plan-policy').onchange=$('plan-day').onchange=()=>{dayFeedback='';refreshPlan();};
  for(const b of all('[data-offset]')) b.onclick=()=>{dayFeedback='';changePlanDay(dayRules.dayAt(+b.dataset.offset));};
  $('plan-all').onchange=()=>{
    const value=$('plan-all').checked;
    for (const row of dayDraft) row.wanted=value;
    refreshPlan();
  };
  $('cmd').addEventListener('paste',e=>{
    const text=e.clipboardData?.getData('text/plain')||'';
    if(mode!=='text'||!text.trim() || picking)return;
    if (!/[\n\r]/.test(text.trim())&&!looksLikePlan(text)) return;
    e.preventDefault();
    openPlan(text.trim());
  });
}
function planTime(t) {
  const {start,end}=t.plan;
  if(!end)return atTime(start,true);
  const a=atTime(start,true),b=atTime(end,true);
  return a+' – '+(dayKey(new Date(start))===dayKey(new Date(end))?b.slice(b.indexOf(' ')+1):b);
}
function planMeta(t) {
  if(t.snoozed)return planTime(t)+' · '+atTime(t.dueAt,true)+' 再提醒';
  const p=t.plan;
  const status=p.phase==='point'?'提醒':p.phase==='end'?'结束时提醒':p.both?'开始和结束提醒':'开始时提醒';
  return planTime(t)+' · '+status;
}
function planPhase(t) {
  const p=t.plan;
  if(p.both && p.phase==='start' && p.end<=Date.now())return '结束';
  return t.snoozed?'稍后提醒':p.phase==='point'?'提醒':p.phase==='end'?'结束':p.end<=Date.now()?'已结束':'开始';
}
let planAlertKey='';
function notifyPlan(due) {
  const set=due.filter(t=>t.plan), lead=set[0];
  if(!lead)return;
  // An unanswered start alert must not silence the end or the following appointment.
  const deadline=t=>t.plan.phase==='start' && t.plan.both && t.plan.end<=Date.now()?t.plan.end:t.dueAt;
  const current=JSON.stringify(set.map(t=>[t.id,deadline(t),t.title]));
  if(current===planAlertKey)return;
  planAlertKey=current;
  set.sort((a,b)=>deadline(a)-deadline(b)||Number(planPhase(b)==='结束')-Number(planPhase(a)==='结束'));
  selectedDue=lead.id;
  const ids=new Map(set.map(t=>[t.id,t.dueAt]));
  const decide=later=>{
    const now=Date.now();
    closeDialog();
    for(const t of state.items) {
      if(!t.plan||t.status!=='running'||t.dueAt!==ids.get(t.id))continue;
      if(later && !(t.plan.both && t.plan.phase==='start' && t.plan.end<=now+minutes(5))) {
        t.dueAt=now+minutes(5);t.snoozed=true;
      }
      else dayRules.acknowledge(t,now);
    }
    commit();
  };
  const sameTime=set.every(t=>deadline(t)===deadline(lead));
  const title=set.length>1?(sameTime?atTime(deadline(lead),true)+' · ':'')+set.length+' 项行程':lead.title;
  const message=set.length>1?set.map(t=>(sameTime?'':atTime(deadline(t),true)+' · ')+planPhase(t)+' · '+t.title).join('\n'):planPhase(lead)+' · '+planTime(lead);
  const actions=[['知道了','primary',()=>decide(false)]];
  if(set.length===1 && !(lead.plan.both && lead.plan.phase==='start' && lead.plan.end<=Date.now()+minutes(5)))
    actions.unshift(['5 分钟后再提醒','secondary',()=>decide(true)]);
  openDialog('alert',title,message,actions);
  showDesktopMessage({id:lead.id,title},message);ring();
}
