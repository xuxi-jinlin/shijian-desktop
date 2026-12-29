const root = document.getElementById('sj-office');
const $ = key => root.querySelector('#sj-' + key);
const all = selector => [...root.querySelectorAll(selector)];
const on = (key, fn) => $(key).addEventListener('click', fn);
const setText = (el, value) => { if (el.textContent !== String(value)) el.textContent = value; };
const buttonLabel = (el, glyph, label) => {el.innerHTML = icon(glyph); el.append(label);};
const pad = value => String(value).padStart(2,'0');
const dayKey = d => [d.getFullYear(),pad(d.getMonth()+1),pad(d.getDate())].join('-');
const hhmm = d => pad(d.getHours())+':'+pad(d.getMinutes());
const minutes = n => n * 60000;
const remaining = (item, at) => item.status === 'paused' ? item.left : Math.max(0, item.dueAt - (held(item)?state.activity.started:at));
const pending = item => item.status !== 'done';
const key = 'shijian.local.preview.v1';
let state = { version:1, items:[], focus:null, preset:25, sound:true, desktop:!!winHost, activity:null, pet:petPrefs() };
let mode = 'text', historyOpen = false, dialog = '', selectedDue = '', returnFocus = null;
let lastDate, toastTimer, audio, suggestedAlarm;
const initialTitle = document.title;

function asClock(ms) {
  const seconds = Math.ceil(Math.max(0,ms)/1000);
  const h = Math.floor(seconds/3600), m = Math.floor(seconds/60)%60;
  return (h ? pad(h)+':' : '')+pad(m)+':'+pad(seconds%60);
}
function asDuration(ms) {
  const s = Math.ceil(ms/1000), h = Math.floor(s/3600), m = Math.floor(s/60)%60;
  return [h && h+' 小时',m && m+' 分钟',(s%60) && (s%60)+' 秒'].filter(Boolean).join(' ');
}
function atTime(time, withSeconds = false) {
  const d = new Date(time), today = new Date(), tomorrow = new Date(today);
  tomorrow.setDate(today.getDate()+1);
  const name = dayKey(d) === dayKey(today) ? '今天' : dayKey(d) === dayKey(tomorrow) ? '明天' :
    (today.getFullYear() === d.getFullYear() ? '' : d.getFullYear()+'年')+(d.getMonth()+1)+'月'+d.getDate()+'日';
  return name+' '+hhmm(d)+(withSeconds && d.getSeconds() ? ':'+pad(d.getSeconds()) : '');
}
function restore(value) {
  if (!value || value.version !== 1 || !Array.isArray(value.items)) return false;
  state = {
    version:1, sound:value.sound !== false, focus: value.focus,
    activity:storedActivity(value.activity),
    pet:petPrefs(value.pet),
    desktop:typeof value.desktop==='boolean' ? value.desktop : !!winHost,
    preset: Number.isInteger(value.preset) && value.preset > 0 && value.preset <= 999 ? value.preset : 25,
    items: value.items.filter(t => t && typeof t.title === 'string' && typeof t.id === 'string' &&
      ['timer','alarm'].includes(t.kind) && ['running','paused','done'].includes(t.status) &&
      Number.isFinite(t.dueAt) && (t.status !== 'paused' || Number.isFinite(t.left)))
  };
  return true;
}
function warnSave() {
  setText($('note-text'),winHost?'未能存取本地记录。请先导出备份，退出后未保存的事项可能丢失。':'当前无法保存记录，请保持页面打开，刷新或关闭后提醒可能丢失。');
  $('note-text').setAttribute('data-warning','');
}
function save() {
  pushSchedule();
  if (!embedded) {
    try { localStorage.setItem(key, JSON.stringify(state)); } catch { warnSave(); }
  } else if (window.openai?.setWidgetState) {
    const snapshot = JSON.parse(JSON.stringify(state));
    const size = () => new TextEncoder().encode(JSON.stringify(snapshot)).length;
    while (size() > 14500 && snapshot.items.some(t => !pending(t))) {
      snapshot.items.splice(snapshot.items.findIndex(t => !pending(t)),1);
    }
    if (size() > 14500) {warnSave();return;}
    window.openai.setWidgetState({modelContent:null,privateContent:snapshot}).catch(warnSave);
  }
}
function sync(value) {
  if (!restore(value)) return;
  if (dialog && (dialog !== 'alert' || !state.items.some(t => t.id === selectedDue && pending(t) && t.dueAt <= Date.now() && t.status === 'running'))) closeDialog();
  if(dialog==='alert')drawPetDialog();
  render();
}
function toast(msg) {
  clearTimeout(toastTimer);
  setText($('toast'),msg); $('toast').hidden=false;
  toastTimer=setTimeout(()=>{$('toast').hidden=true;},2350);
}
function unlockAudio() {
  if (winHost || !state.sound) return;
  try {
    const Context = window.AudioContext || window.webkitAudioContext;
    if (!Context) return;
    if (!audio || audio.state === 'closed') audio = new Context();
    if (audio.state === 'suspended') audio.resume().catch(()=>{});
  } catch {}
}
function focused() {
  const timers = state.items.filter(t => pending(t) && t.kind === 'timer');
  return timers.find(t=>t.id===state.focus) || timers.find(t=>t.status==='running') || timers[0];
}
function byDeadline(a,b) {
  if (held(a)!==held(b)) return held(a)?1:-1;
  return (a.status === 'paused' ? Infinity : a.dueAt) - (b.status === 'paused' ? Infinity : b.dueAt);
}
function renderHero() {
  if (showActivityHero()) return;
  const t = focused(), paused = t?.status === 'paused';
  setText($('focus-title'),t ? t.title : '专注计时');
  $('state').hidden = !t;
  setText($('state'),paused ? '已暂停' : '计时中');
  buttonLabel($('start'),!t || paused ? 'play' : 'pause',!t ? '开始专注' : paused ? '继续' : '暂停');
  buttonLabel($('adjust'),t ? 'plus' : 'sliders',t ? '5 分钟' : '调整时长');
  $('adjust').setAttribute('aria-label',t ? '增加 5 分钟' : '调整时长');
  $('finish').hidden=!t;
}
function drawSound() {
  $('sound').setAttribute('aria-checked',String(state.sound));
  $('sound').querySelector('[data-icon]').innerHTML = icon(state.sound?'volume':'mute');
}
function action(glyph, name, callback) {
  const el = document.createElement('button');
  el.type='button'; el.className='sj-'+glyph;
  el.setAttribute('aria-label',name);
  if (embedded) el.dataset.tooltip=name;
  else el.title=name;
  el.innerHTML=icon(glyph);
  el.onclick=callback;
  return el;
}
function renderRows() {
  const rows = state.items.filter(t=>historyOpen ? !pending(t) : pending(t))
    .sort(historyOpen ? (a,b)=>b.doneAt-a.doneAt : byDeadline);
  setText($('list-title'), historyOpen ? '已完成' : '我的提醒');
  const hasActivity=!!state.activity && !historyOpen;
  setText($('count'),rows.length+Number(hasActivity));
  showActivityRow();
  buttonLabel($('history'),historyOpen?'back':'history',historyOpen?'返回提醒':'已完成');
  $('empty').hidden = !!rows.length || hasActivity;
  $('try').hidden = historyOpen;
  setText($('empty-text'),historyOpen?'还没有完成的事项':'还没有待提醒的事项');
  $('rows').replaceChildren();
  for (const t of rows) {
    const timer=t.kind==='timer';
    const row=document.createElement('div'); row.className='sj-item';
    const type=document.createElement('span');
    type.className='sj-type'+(!timer && !historyOpen?' sj-alarm':'');
    type.innerHTML=icon(historyOpen?'checked':timer?'timer':'alarm');
    const text = document.createElement(timer && !historyOpen && !state.activity ? 'button':'div');
    text.className='sj-item-text';
    if (text.tagName==='BUTTON') {
      text.type='button';
      text.setAttribute('aria-label','查看计时 · '+t.title);
      text.onclick=()=>{state.focus=t.id;renderHero();tick();save();};
    }
    const name=document.createElement('strong'); name.textContent=t.title;
    const when=document.createElement('small');
    if (historyOpen) when.textContent = (t.plan?planTime(t)+' · ':'')+atTime(t.doneAt)+' 完成';
    else if (held(t)) {
      when.textContent='已暂停 · 活动结束 '+asDuration(remaining(t,state.activity.started))+'后提醒';
      row.classList.add('sj-waiting');
    }
    else if (timer) when.dataset.timerId=t.id;
    else if (t.plan) when.textContent=planMeta(t);
    else when.textContent = atTime(t.dueAt,true)+' 提醒';
    text.append(name,when);
    const buttons=document.createElement('div'); buttons.className='sj-tools';
    if (!historyOpen) {
      if (timer && !held(t)) buttons.append(action(t.status==='paused'?'play':'pause',t.status==='paused'?'继续计时':'暂停计时',()=>toggle(t)));
      buttons.append(action('checked','标记为已完成',()=>complete(t)));
    }
    const remove=action('trash','删除提醒',()=>confirmRemoval(t));
    remove.classList.add('sj-remove'); buttons.append(remove);
    row.append(type,text,buttons); $('rows').append(row);
  }
}
function render() {
  drawSound();
  drawDesktop();
  renderHero();
  renderRows();
  updateAfterForm();
  refreshPlan();
  tick();
  if (embedded) all('button,select').forEach(el=>el.classList.add('cursor-interaction'));
}
function commit() {save();render();}
function tick() {
  const now = Date.now(), d = new Date(now), today=dayKey(d);
  if (lastDate !== today) {
    $('day').min=today;
    setText($('today'),(d.getMonth()+1)+'月'+d.getDate()+'日  星期'+'日一二三四五六'[d.getDay()]);
    if (lastDate) {renderRows(); previewCommand();refreshPlan();}
    lastDate = today;
  }
  const focus = focused();
  const digits=asClock(state.activity ? Math.floor((now-state.activity.started)/1000)*1000 : focus ? remaining(focus,now) : minutes(state.preset));
  setText($('display'),digits);
  $('display').classList.toggle('sj-long',digits.length>5);
  $('display').classList.toggle('sj-vlong',digits.length>8);
  for (const node of all('[data-timer-id]')) {
    const row=state.items.find(t=>t.id===node.dataset.timerId);
    if (!row) continue;
    const paused=row.status==='paused';
    const time=asClock(remaining(row,now));
    setText(node, paused ? '已暂停 · 剩余 '+time : '剩余 '+time+' · '+atTime(row.dueAt,true)+' 到时');
  }
  const due=state.items.filter(t=>t.status==='running' && !held(t) && t.dueAt<=now).sort(byDeadline);
  if (!embedded) {
    const title=due.length?'时间到了 · '+due[0].title:state.activity?digits+' · '+state.activity.name:focus?digits+' · '+focus.title:initialTitle;
    if (document.title!==title) document.title=title;
  }
  if (due.length && dialog!=='alert') {
    if (due[0].plan) notifyPlan(due);
    else notify(due[0]);
  } else if (planAlertKey && dialog==='alert') notifyPlan(due);
  drawPet(now);
}
function add(spec) {
  unlockAudio();
  const now=Date.now();
  const t={
    id:now.toString(36)+'-'+Math.random().toString(36).slice(2,9),
    title:spec.title.trim(), kind:spec.kind, status:'running',
    dueAt:spec.kind==='timer'?now+spec.durationMs:spec.dueAt
  };
  if (t.kind==='timer') {t.durationMs=spec.durationMs;state.focus=t.id;}
  if (spec.demo)t.demo=true;
  state.items.unshift(t);
  historyOpen=false;
  commit();
  if (t.kind==='alarm') toast('已设置 · '+atTime(t.dueAt,true)+' 提醒');
}
function toggle(t) {
  if (!t || !pending(t)) return;
  unlockAudio();
  const now=Date.now();
  if (t.status==='paused') {
    t.dueAt=now+t.left; t.status='running'; delete t.left;
  } else {
    if (t.dueAt<=now) return tick();
    t.left=t.dueAt-now;t.status='paused';
  }
  state.focus=t.id;
  commit();
}
function complete(t) {
  t.status='done';t.doneAt=Date.now();delete t.left;
  if (t.report?.summaryOnly || t.demo) state.items=state.items.filter(item=>item.id!==t.id);
  delete t.report;
  if (state.focus===t.id) state.focus=null;
  commit();
}
function setMode(next) {
  mode=next;
  for(const el of all('[data-mode]')) el.setAttribute('aria-pressed',String(el.dataset.mode===mode));
  $('free').hidden=mode!=='text'; $('manual').hidden=mode==='text'||mode==='after';
  $('after').hidden=mode!=='after';
  $('submit').disabled=false;
  $('duration').hidden=mode!=='timer'; $('absolute').hidden=mode!=='alarm';
  $('error').hidden=true;
  $('title').placeholder=mode==='timer'?'例如，整理项目资料':'例如，参加部门例会';
  if (mode==='after') updateAfterForm();
  else if (mode==='text') previewCommand();
  else buttonLabel($('submit'),mode==='timer'?'play':'plus',mode==='timer'?'开始计时':'添加提醒');
}
function setDateDefault() {
  const d=new Date(Date.now()+minutes(30));
  d.setMinutes(Math.ceil(d.getMinutes()/5)*5,0,0);
  $('day').value=dayKey(d);
  $('time').value=hhmm(d);
}
function previewCommand() {
  if (mode!=='text') return;
  const raw=$('cmd').value.trim();
  if (looksLikePlan(raw)) {
    suggestedAlarm=null;
    $('examples').hidden=true;$('result').hidden=false;$('result').classList.remove('sj-unparsed');
    setText($('result'),'识别到行程，请核对日期、时间和事项。');
    buttonLabel($('submit'),'agenda','核对整天行程');
    return;
  }
  const after=parseActivityCommand(raw);
  if (after) {
    suggestedAlarm=null;
    $('examples').hidden=true;$('result').hidden=false;
    $('result').classList.toggle('sj-unparsed',!after.ok);
    setText($('result'),after.ok?[after.activity+'结束后',after.title,after.postpone?'顺延已有安排':''].filter(Boolean).join(' · '):after.error);
    buttonLabel($('submit'),'flag','设置结束提醒');
    return;
  }
  const result=parseOfficeCommand(raw);
  suggestedAlarm = result.ok && result.kind === 'alarm' ? result.dueAt : null;
  $('examples').hidden = !!raw;
  $('result').hidden = !raw;
  $('result').classList.toggle('sj-unparsed',!result.ok);
  const isTimer=result.ok && result.kind==='timer';
  if (raw) setText($('result'),result.ok ?
    (isTimer?'倒计时 '+asDuration(result.durationMs):atTime(result.dueAt,true)+' 提醒')+' · '+result.title : result.error);
  buttonLabel($('submit'), isTimer ? 'play':'plus',isTimer?'开始计时':'添加提醒');
}
function readForm() {
  if (mode==='text') {
    const result=parseOfficeCommand($('cmd').value);
    if (result.ok && result.kind==='alarm' && suggestedAlarm && suggestedAlarm!==result.dueAt) {
      suggestedAlarm=result.dueAt;
      return {error:'刚才的时间已过。要改到'+atTime(result.dueAt,true)+'，请再点一次添加。'};
    }
    return result;
  }
  const title=$('title').value.trim();
  if (!title) return {error:'请先写下要做的事。'};
  if (mode==='timer') {
    const n=$('length').valueAsNumber;
    if (!Number.isInteger(n) || n<1 || n>9999) return {error:'请填写 1 到 9999 之间的整数时长。'};
    return {ok:true,kind:'timer',title,durationMs:n*Number($('unit').value)};
  }
  const when=new Date($('day').value+'T'+$('time').value);
  if (!$('day').value || !$('time').value || !Number.isFinite(when.getTime())) return {error:'请选择提醒日期和时刻。'};
  if (when<=new Date()) return {error:'这个时间已经过了，请选择将来的时间。'};
  return {ok:true,kind:'alarm',title,dueAt:when.getTime()};
}
$('form').addEventListener('submit',event=>{
  event.preventDefault();
  if (picking) return;
  if (mode==='after') return startActivity();
  if (mode==='text') {
    if (looksLikePlan($('cmd').value)) return openPlan($('cmd').value.trim(),true);
    const after=parseActivityCommand($('cmd').value);
    if (after?.ok) return setupAfterForm(after);
    if (after) {
      setText($('result'),after.error);$('result').style.color='var(--sj-red)';return;
    }
  }
  const result=readForm();
  if (!result.ok) {
    if (mode==='text' && $('cmd').value.trim()) {
      setText($('result'),result.error); $('result').classList.remove('sj-unparsed'); $('result').style.color='var(--sj-red)';
    } else {
      setText($('error'),result.error);$('error').hidden=false;
    }
    return;
  }
  $('result').style.color='';
  add(result);
  if (mode==='text') {$('cmd').value='';previewCommand();}
  else {$('title').value=''; if(mode==='alarm') setDateDefault();}
  $('error').hidden=true;
});
$('form').addEventListener('input',()=>{
  $('error').hidden=true;$('result').style.color='';previewCommand();
});
for (const b of all('[data-mode]')) b.onclick=()=>setMode(b.dataset.mode);
for (const b of all('[data-example]')) b.onclick=()=>{
  $('cmd').value=b.dataset.example; $('error').hidden=true;
  $('result').style.color='';previewCommand();$('cmd').focus();
};
on('history',()=>{historyOpen=!historyOpen;render();});
on('sound',()=>{
  state.sound=!state.sound; drawSound(); save();
  if (state.sound) ring(true);
  else stopSound();
});
on('start',()=>{
  const t=focused();
  if (t) toggle(t);
  else add({kind:'timer',durationMs:minutes(state.preset),title:'专注计时'});
});
on('finish',()=>{const t=focused();if(t)complete(t);});
on('adjust',()=>{
  const t=focused();
  if (!t) return adjustPreset();
  if (t.status==='paused') t.left+=minutes(5);
  else t.dueAt+=minutes(5);
  t.durationMs+=minutes(5);
  commit();
});
on('try',()=>add({kind:'timer',durationMs:5000,title:'起来活动一下',demo:true}));

function closeDialog() {
  if (dialog==='alert') {stopSound();closeDesktopMessage();}
  if (dialog==='pet-test')stopSound();
  dialog='';selectedDue='';planAlertKey='';$('overlay').hidden=true;
  root.querySelector('.sj-layout').inert=false;
  drawPet();
  if (returnFocus?.isConnected && !returnFocus.closest('[hidden]')) returnFocus.focus({preventScroll:true});
  returnFocus=null;
}
function openDialog(type,title,description,actions) {
  if (!dialog) returnFocus=document.activeElement;
  dialog=type;
  $('toast').hidden=true;
  setText($('dialog-title'),title);setText($('dialog-desc'),description);
  $('agenda-summary').replaceChildren();$('agenda-summary').hidden=true;
  $('dialog-desc').hidden=!description;
  $('custom').hidden=type!=='preset';
  $('dialog-symbol').hidden=type!=='alert';
  $('dialog-symbol').innerHTML=icon('ring');
  $('dialog-actions').replaceChildren();
  for(const [label,style,fn] of actions) {
    const b=document.createElement('button');b.type='button';b.className='sj-'+style;
    if (embedded) b.classList.add('cursor-interaction');
    b.textContent=label;b.onclick=fn;$('dialog-actions').append(b);
  }
  root.querySelector('.sj-layout').inert=true;
  drawPetDialog();
  $('overlay').hidden=false;
  const first=['alert','pet-test','pet-settings'].includes(type) ? $('dialog-actions').lastElementChild : $('dialog-actions').firstElementChild;
  first.focus({preventScroll:true});
  if (embedded || root.getBoundingClientRect().top>0) {
    const rect=first.getBoundingClientRect();
    if(rect.top<0 || rect.bottom>window.innerHeight)first.scrollIntoView({block:'center'});
  }
}
function notify(t) {
  selectedDue=t.id;
  const delayed= Date.now()-t.dueAt>60000;
  const info = t.report && !t.snoozed ? activityReportText(t.report)+
    ' · 用时 '+(t.report.elapsed<1000?'不到 1 秒':asDuration(t.report.elapsed)) :
    delayed ? '原定于'+atTime(t.dueAt,true)+' 提醒' :
    t.snoozed ? '稍后提醒时间到了' : t.kind==='timer' ? asDuration(t.durationMs)+'，时间到了' : atTime(t.dueAt,true)+' 的提醒';
  const actions=[['知道了','primary',()=>applyDecision(state.items.find(x=>x.id===t.id),false)]];
  if(!t.report?.summaryOnly) actions.unshift(['5 分钟后再提醒','secondary',()=>applyDecision(state.items.find(x=>x.id===t.id),true)]);
  openDialog('alert',t.title,info,actions);
  showReport(t);
  showDesktopMessage(t,info);
  ring();
}
function confirmRemoval(t) {
  openDialog('remove','删除这条提醒？',t.title,[
    ['取消','secondary',closeDialog],
    ['删除','danger',()=>{state.items=state.items.filter(x=>x.id!==t.id);closeDialog();commit();}]
  ]);
}
function highlightPreset() {
  for(const el of all('[data-min]')) el.setAttribute('aria-pressed',String(Number(el.dataset.min)===$('minutes').valueAsNumber));
  $('custom-error').hidden=true;
}
function applyPreset() {
  const n=$('minutes').valueAsNumber;
  if (!Number.isInteger(n)||n<1||n>999) {
    setText($('custom-error'),'请输入 1 到 999 之间的整数分钟。');$('custom-error').hidden=false;return;
  }
  state.preset=n;closeDialog();commit();
}
function adjustPreset() {
  $('minutes').value=state.preset;highlightPreset();
  openDialog('preset','调整专注时长','',[['取消','secondary',closeDialog],['确定','primary',applyPreset]]);
}
$('custom').onsubmit=event=>{event.preventDefault();applyPreset();};
$('minutes').oninput=highlightPreset;
for (const b of all('[data-min]')) b.onclick=()=>{$('minutes').value=b.dataset.min;highlightPreset();};
$('overlay').onclick=event=>{if(event.target===$('overlay') && dialog!=='alert')closeDialog();};
root.addEventListener('keydown',e=>{
  if (!dialog) return;
  if (e.key==='Escape' && dialog!=='alert') {e.preventDefault();closeDialog();}
  if (e.key==='Tab') {
    const controls=[...$('overlay').querySelectorAll('button,input')].filter(b=>!b.disabled&&!b.closest('[hidden]'));
    const first=controls[0],last=controls[controls.length-1];
    if(e.shiftKey && document.activeElement===first) {e.preventDefault();last.focus();}
    else if(!e.shiftKey && document.activeElement===last) {e.preventDefault();first.focus();}
  }
});
for (const el of all('[data-icon]')) el.innerHTML=icon(el.dataset.icon);
if (embedded) {
  restore(window.openai?.widgetState?.privateContent);
  window.addEventListener('openai:set_globals',event=>{
    const saved=event.detail?.globals?.widgetState?.privateContent;
    if (saved) sync(saved);
  });
  setText($('note-text'),'预览版 · 仅在预览打开时演示提醒。');
} else {
  try {restore(JSON.parse(localStorage.getItem(key)));} catch { warnSave(); }
  window.addEventListener('storage',event=>{
    if (event.key!==key || !event.newValue) return;
    try {sync(JSON.parse(event.newValue));} catch {}
  });
}
initBackups();
initPet();
initPlan();
initActivity();
initDesktop();
setDateDefault();
setMode('text');
render();
root.addEventListener('pointerdown',unlockAudio,{passive:true});
root.addEventListener('keydown',unlockAudio);
document.addEventListener('visibilitychange',()=>{if (!document.hidden)tick();});
window.addEventListener('pageshow',tick);
window.setInterval(tick,250);
if (embedded && globalThis.Tweak) {
  const design={color:'#147e6c',radius:21};
  const style=()=>{
    root.style.setProperty('--sj-main',design.color);
    root.style.setProperty('--sj-round',design.radius+'px');
  };
  const tweak=new Tweak({container:root,onChange:style});
  tweak.addColorPicker(design,'color',{label:'主题色',reference:'--sj-main'});
  tweak.addSlider(design,'radius',{label:'圆角',min:6,max:30,unit:'px'});
}
