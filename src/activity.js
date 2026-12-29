// Web uses a selected video track's lifetime. The desktop host tracks a window
// or tab by token. Keep the selected tab title in memory, outside saved state.
let watchMode='manual', liveWatch=null, picking=false;
const featureAllowed=()=>!!winHost || !embedded && window.isSecureContext &&
  typeof navigator.mediaDevices?.getDisplayMedia==='function' &&
  (document.permissionsPolicy || document.featurePolicy)?.allowsFeature?.('display-capture')!==false;
const runningTasks = () => state.items.filter(t=>t.status==='running');
const canHold = () => runningTasks().filter(t=>t.dueAt>Date.now());
const held = t => t.status==='running' && !!state.activity?.held.includes(t.id);
const heldTasks = () => state.items.filter(held).sort((a,b)=>a.dueAt-b.dueAt);
const activityKey = () => Date.now().toString(36)+'-'+Math.random().toString(36).slice(2,10);
function storedActivity(a) {
  return a && typeof a.id==='string' && typeof a.name==='string' && typeof a.title==='string' &&
    Number.isFinite(a.started) && a.started>0 && Array.isArray(a.held) && a.held.every(id=>typeof id==='string') ? a : null;
}
function afterError(message) {
  setText($('error'),message);$('error').hidden=false;
}
function updateAfterForm() {
  if (mode!=='after') return;
  const available=featureAllowed(), count=canHold().length;
  if (!available) watchMode='manual';
  const auto=watchMode==='auto';
  const hold=$('hold');
  hold.disabled=!count || picking;
  if(!count) hold.checked=false;
  setText($('hold-count'),count?'共 '+count+' 项':'暂无可顺延的安排');
  setText($('hold-hint'),!count?'可以单独设置一条结束提醒。':hold.checked?
    '结束时列出下一步。活动持续多久，已有倒计时和定时提醒就推后多久。':'不勾选时，已有提醒仍按原时间响起。');
  $('followup').placeholder=hold.checked?'可留空，结束时显示后续安排':'例如，给客户回电话';
  for (const b of all('[data-watch]')) {
    b.disabled=picking || (b.dataset.watch==='auto'&&!available);
    b.setAttribute('aria-pressed',String(b.dataset.watch===watchMode));
  }
  setText($('watch-tip'),winHost&&auto?
    '只监视一个网页时，请在弹窗中选「浏览器标签页」。若列表为空，可点「在浏览器中选」，只共享目标标签页给本机辅助页。':auto?
    '选择游戏窗口或标签页。关闭它或停止共享就会提醒。浏览器会共享画面，时笺不查看、不录制、不上传。':
    winHost?'活动结束后，打开时笺，点击上方的「结束游戏」或「结束活动」。':
    (available?'无需共享画面。':'当前浏览器不支持选择窗口。')+'活动结束后，回到本页点击上方的结束按钮。');
  $('submit').disabled=picking || !!state.activity;
  const pickLabel=winHost?'选择窗口或标签页并开始':'选择窗口并开始';
  const pendingLabel=winHost?'正在选择…':'正在选择窗口…';
  buttonLabel($('submit'),auto?'window':'play',state.activity?'已有活动进行中':picking?pendingLabel:auto?pickLabel:'开始活动');
}
function setupAfterForm(parsed) {
  if (state.activity) return afterError('已有活动进行中，请先结束或取消上方活动。');
  $('activity-name').value=parsed.activity;
  $('followup').value=parsed.title;
  $('hold').checked=parsed.postpone;
  setMode('after');
  if (parsed.postpone && !canHold().length) {
    afterError('还没有可顺延的安排。请填一件结束后要做的事，或先添加提醒。');
  }
}
function stopWatching() {
  if (!liveWatch) return;
  if (liveWatch.token) {cancelWindowsWatch(liveWatch.token);liveWatch=null;return;}
  const {stream,track,onEnd}=liveWatch;
  liveWatch=null;
  track.removeEventListener('ended',onEnd);
  stream.getTracks().forEach(t=>t.stop());
}
async function chooseWindow() {
  if(winHost)return chooseWindowsWindow();
  if(!featureAllowed()) throw new Error('当前窗口无法使用浏览器共享，请选择手动结束。');
  let stream;
  try {
    stream=await navigator.mediaDevices.getDisplayMedia({
      video:{displaySurface:'window',frameRate:{ideal:1,max:1}},audio:false,
      monitorTypeSurfaces:'exclude',selfBrowserSurface:'exclude',surfaceSwitching:'exclude'
    });
  } catch (e) {
    throw new Error(e.name==='NotAllowedError'||e.name==='AbortError'?
      '没有选择窗口，原安排未改变。可以重新选择，或改用手动结束。':
      '浏览器未能连接窗口。请用 Edge 或 Chrome 打开本页，或改用手动结束。');
  }
  const track=stream.getVideoTracks()[0];
  const type=track?.getSettings?.().displaySurface;
  if (!['window','browser'].includes(type) || track.readyState!=='live') {
    stream.getTracks().forEach(t=>t.stop());
    throw new Error('请选择一个应用窗口或标签页。已停止共享，不会监视整个屏幕。');
  }
  return stream;
}
function attachWatch(stream,id) {
  if(stream.token) {
    liveWatch={id,token:stream.token,kind:stream.kind,title:stream.title,shared:!!stream.shared,unavailable:false};
    return;
  }
  const track=stream.getVideoTracks()[0];
  const onEnd=()=>{
    if (liveWatch?.track!==track || state.activity?.id!==id) return;
    finishActivity(false,true);
  };
  liveWatch={stream,track,onEnd,id};
  track.addEventListener('ended',onEnd,{once:true});
}
function releaseUnattached(stream) {
  if(stream?.token)cancelWindowsWatch(stream.token);
  else stream?.getTracks().forEach(t=>t.stop());
}
function busyPicking(value) {
  picking=value;
  for(const b of all('[data-mode]')) b.disabled=value || (b.dataset.mode==='after' && !!state.activity);
  for(const id of ['activity-name','followup','end-activity','cancel-activity','reconnect']) $(id).disabled=value;
  updateAfterForm();
}
async function startActivity() {
  if (picking || state.activity) return;
  const name=$('activity-name').value.trim(),title=$('followup').value.trim(),postpone=$('hold').checked;
  if (!name) return afterError('请填写当前活动，例如「打游戏」。');
  if (!title && (!postpone || !canHold().length)) return afterError('请填写结束后要做的事，或勾选「顺延已有安排」。');
  const auto=watchMode==='auto';
  let stream;
  $('error').hidden=true;
  unlockAudio();
  busyPicking(true);
  try {
    if (auto) stream=await chooseWindow();
    const started=Date.now();
    if (state.activity || dialog==='alert' || runningTasks().some(t=>t.dueAt<=started)) {
      throw new Error('已有活动或到点提醒，请先处理再开始。');
    }
    const heldIds=postpone?canHold().map(t=>t.id):[];
    if (!title && !heldIds.length) throw new Error('可顺延的安排已改变，请填写结束提醒。');
    const a={id:activityKey(),name,title,started,auto,held:heldIds};
    if (stream) {attachWatch(stream,a.id);stream=null;}
    state.activity=a;
    historyOpen=false;
    $('cmd').value='';$('followup').value='';$('hold').checked=false;
    setMode('text');
    commit();
  } catch(e) { afterError(e.message); }
  finally {
    releaseUnattached(stream);
    busyPicking(false);
  }
}
async function reconnectWindow() {
  if (picking || !state.activity || (liveWatch && !liveWatch.unavailable)) return;
  if (liveWatch) {stopWatching();render();}
  const id=state.activity.id;
  busyPicking(true);
  let stream;
  try {
    stream=await chooseWindow();
    if (state.activity?.id!==id) return;
    attachWatch(stream,id);stream=null;
    render();
  } catch(e) {toast(e.message);}
  finally {
    releaseUnattached(stream);
    busyPicking(false);
  }
}
function finishActivity(cancel=false, fromWindow=false) {
  const a=state.activity;
  if (!a) return;
  const fromTab=fromWindow && liveWatch?.kind==='tab';
  const shared=fromTab && liveWatch?.shared;
  stopWatching();
  const now=Date.now();
  const elapsed=Math.max(0,now-a.started);
  const shifted=heldTasks();
  state.activity=null;
  historyOpen=false;
  if (dialog && dialog!=='alert') closeDialog();
  if (cancel) {
    commit();
    if (!dialog) toast('已取消活动，原提醒时间保持不变');
    return;
  }
  for (const t of shifted) dayRules.shift(t,elapsed);
  const first=shifted[0];
  const title=a.title || (first?'接下来先做 · '+first.title:'当前没有待办安排');
  const report={
    name:a.name,fromWindow,elapsed,summaryOnly:!a.title,
    schedule:shifted.map(t=>({title:t.title,dueAt:t.dueAt}))
  };
  if(fromTab)report.fromTab=true;
  if(shared)report.shared=true;
  state.items.unshift({id:activityKey(),kind:'alarm',status:'running',title,dueAt:now,report});
  commit();
}
function requestCancelActivity() {
  if (!state.activity) return;
  const warning=heldTasks().length?'原有安排将恢复原时间，已到点的事项会立刻提醒。':'';
  openDialog('cancelActivity','取消当前活动？','取消后不再发送这次结束提醒。'+warning,[
    ['继续活动','secondary',closeDialog],
    ['取消活动','danger',()=>finishActivity(true)]
  ]);
}
function showActivityHero() {
  const a=state.activity;
  if (liveWatch && liveWatch.id!==a?.id) stopWatching();
  const connected=!!liveWatch;
  const unavailable=!!liveWatch?.unavailable;
  const reconnect=!!(a?.auto && (!connected || unavailable));
  $('start').hidden=$('adjust').hidden=!!a;
  $('end-activity').hidden=$('cancel-activity').hidden=$('live-info').hidden=!a;
  $('reconnect').hidden=!reconnect || !featureAllowed();
  root.querySelector('.sj-hero').classList.toggle('sj-on-break',!!a);
  root.querySelector('.sj-focus-label [data-icon]').innerHTML=icon(a?'flag':'timer');
  $('display').setAttribute('aria-label',a?'活动已用时间':'剩余时间');
  root.querySelector('[data-mode="after"]').disabled=!!a || picking;
  if (winHost) {
    $('live-info').title=liveWatch?.title||'';
    if (!a)setText($('live-info'),'');
  }
  if (!a) return false;
  $('finish').hidden=true;
  setText($('focus-title'),a.name);
  $('state').hidden=false;
  const watching=liveWatch?.kind==='tab'?'正在监视标签页':'正在监视窗口';
  const disconnected=winHost?'需重新选择':'需重新选择窗口';
  setText($('state'),unavailable?'检测暂不可用':connected?watching:reconnect?disconnected:'手动结束');
  const count=heldTasks().length;
  const summary=[a.title?'结束后提醒我'+a.title:'结束时查看安排',count?count+' 项已暂停':''].filter(Boolean);
  if(liveWatch?.title) {
    const chars=Array.from(liveWatch.title);
    summary.unshift('「'+(chars.length>26?chars.slice(0,25).join('')+'…':liveWatch.title)+'」');
  }
  if(unavailable)summary.unshift('请重新选择或手动结束');
  setText($('live-info'),summary.join(' · '));
  buttonLabel($('end-activity'),'check',a.name==='打游戏'?'结束游戏':'结束活动');
  return true;
}
function showActivityRow() {
  $('activity-row').hidden=!state.activity || historyOpen;
  if ($('activity-row').hidden) return;
  const a=state.activity;
  setText($('activity-row-title'),a.title || '查看接下来的安排');
  const hint=liveWatch?.unavailable?' · 检测暂不可用，可手动结束':
    a.auto&&!liveWatch?(winHost?' · 监视已断开，请重新选择或手动结束':' · 自动监视未连接，请重选窗口或手动结束'):'';
  setText($('activity-row-info'),a.name+'结束时提醒'+hint);
}
function showReport(t) {
  const box=$('agenda-summary');
  const list=t.report?.schedule;
  if (!Array.isArray(list) || !list.length || t.snoozed) return;
  box.hidden=false;
  const heading=document.createElement('strong');
  heading.textContent='已顺延的安排（'+list.length+'）';
  box.append(heading);
  for (const item of list) {
    const row=document.createElement('div'),name=document.createElement('span'),time=document.createElement('time');
    name.textContent=item.title;
    time.textContent=atTime(item.dueAt,true);
    row.append(name,time);box.append(row);
  }
}
function activityReportText(report) {
  if(!report.fromWindow)return report.name+'已结束';
  if(!winHost)return '窗口共享已结束';
  return report.fromTab?(report.shared?'标签页共享已结束':'所选标签页已关闭'):'所选窗口已关闭';
}
function initActivity() {
  watchMode=featureAllowed()?'auto':'manual';
  if(winHost) {
    buttonLabel(root.querySelector('[data-watch="auto"]'),'window','监视窗口或标签页');
    setText($('reconnect'),'重新选择');
  }
  $('hold').onchange=updateAfterForm;
  for (const b of all('[data-watch]')) b.onclick=()=>{
    $('error').hidden=true;watchMode=b.dataset.watch;updateAfterForm();
  };
  on('end-activity',()=>finishActivity());
  on('cancel-activity',requestCancelActivity);
  on('reconnect',reconnectWindow);
  window.addEventListener('pagehide',stopWatching);
  window.addEventListener('pageshow',()=>{if(state.activity)render();});
}
