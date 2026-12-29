// Only bundled into the Windows app. Uses local WebView2 messages.
let showCompanion=true,requestForWindow=null;
const petKey='shijian.native.pet.v1';
function setWindowsPet(show) {
  showCompanion=show;
  try{localStorage.setItem(petKey,show?'1':'0');}catch{}
  if(show)state.pet.enabled=true;
  if(dialog==='pet-settings')refreshPetSettings();
  drawPet();
  save();
}
function windowsPet(){
  try{showCompanion=localStorage.getItem(petKey)!=='0';}catch{}
  return {
    available:()=>true,
    isOpen:()=>state.pet.enabled&&showCompanion,
    toggle:()=>setWindowsPet(!showCompanion),
    // Disabling pet reminders hides the native form via the next schedule.
    close(){}
  };
}
function chooseWindowsWindow() {
  return new Promise((resolve,reject)=>{
    if(requestForWindow)return reject(new Error('已在选择窗口或标签页。'));
    const token=activityKey();
    requestForWindow={token,resolve,reject};
    winHost.postMessage({type:'pick',token});
  });
}
function cancelWindowsWatch(token){winHost.postMessage({type:'unwatch',token});}
function sendWindowsSchedule() {
  const items=state.items.filter(t=>t.status==='running'&&!held(t)).map(t=>{
    const p=t.plan;
    const detail=t.snoozed?'稍后提醒时间到了':t.report?
      activityReportText(t.report)+
      (t.report.schedule?.length?' · 已顺延 '+t.report.schedule.length+' 项':''):
      p?planPhase(t)+' · '+planTime(t):t.kind==='timer'?'倒计时结束 · '+asDuration(t.durationMs):'定时提醒';
    return {id:t.id,title:t.title,dueAt:t.dueAt,detail,
      plan:!!p,phase:p?.phase||'',endAt:p?.both&&p.phase==='start'?p.end:0,
      allowSnooze:!t.report?.summaryOnly};
  });
  const rest=state.items.some(t=>t.status==='paused')&&!items.length&&!state.activity;
  const next=items.slice().sort((a,b)=>a.dueAt-b.dueAt)[0];
  const say=state.activity?'等你结束'+state.activity.name+'～':rest?'暂停一下，等你回来。':
    next?(atTime(next.dueAt,true)+' · '+next.title):'我来帮你看时间～';
  winHost.postMessage({type:'schedule',sound:state.sound,desktop:state.desktop,items,
    petName:state.pet.enabled?state.pet.name:'',floating:state.pet.enabled&&showCompanion,
    pose:rest?'sleep':'idle',say,activity:state.activity?.name||''});
}
function windowsDecision(msg){
  const ids=new Map(msg.items.map(t=>[t.id,t.dueAt]));
  const valid=state.items.filter(t=>ids.get(t.id)===t.dueAt&&t.status==='running'&&!held(t));
  if(!valid.length)return pushSchedule();
  if(!valid[0].plan)return applyDecision(valid[0],msg.later&&!valid[0].report?.summaryOnly);
  if(dialog==='alert'&&ids.has(selectedDue))closeDialog();
  const now=Date.now();
  for(const t of valid){
    if(!t.plan)continue;
    if(msg.later&&valid.length===1&&!(t.plan.both&&t.plan.phase==='start'&&t.plan.end<=now+minutes(5))){
      t.dueAt=now+minutes(5);t.snoozed=true;
    }else dayRules.acknowledge(t,now);
  }
  commit();
}
function initWindows(){
  if(!$('note-text').hasAttribute('data-warning'))setText($('note-text'),'关闭窗口后仍在系统托盘运行。电脑休眠或退出时笺后无法准时提醒。');
  const label=$('pet-window').parentElement.firstElementChild;
  setText(label,'悬浮桌宠');
  const options=document.createElement('div');
  options.className='sj-pet-option';
  const name=document.createElement('span');
  name.textContent='小铃 · 独立桌宠';
  const panel=document.createElement('button');
  panel.type='button';panel.textContent='应用连接';
  panel.style.cssText='border-radius:9px;background:var(--sj-fog);color:var(--sj-hot);font-weight:600;font-size:14px;padding:9px 14px';
  panel.onclick=()=>winHost.postMessage({type:'petPanel'});
  options.append(name,panel);
  $('pet-tip').before(options);
  const exit=document.createElement('button');
  exit.type='button';exit.id='sj-native-exit';exit.textContent='退出时笺';
  exit.style.cssText='padding:5px 7px;color:var(--sj-rest);font-size:13px';
  exit.onclick=()=>openDialog('quit','退出时笺？','退出后将停止提醒和监视，小铃可以继续独立运行。再次打开时会恢复已保存的事项，监视目标需要重新选择。',[
    ['取消','secondary',closeDialog],['退出程序','danger',()=>winHost.postMessage({type:'quit'})]]);
  $('backup').after(exit);
  const tag=root.querySelector('.sj-tagline');
  if(tag)tag.textContent='办公提醒 · 桌面版';
  winHost.addEventListener('message',event=>{
    const msg=event.data;
    if(!msg)return;
    switch(msg.type) {
      case 'decision': windowsDecision(msg); break;
      case 'wake': tick(); break;
      case 'floating': setWindowsPet(!!msg.show); break;
      case 'info': if(!dialog)toast(msg.message); break;
      case 'picked':{
        const p=requestForWindow;
        if(!p||p.token!==msg.token)break;
        requestForWindow=null;
        if(msg.ok)p.resolve({token:msg.token,kind:msg.kind==='tab'?'tab':'window',shared:!!msg.shared,
          title:typeof msg.title==='string'?msg.title.trim():''});
        else p.reject(new Error(msg.message||'没有选择窗口或标签页，原安排未改变。'));
        break;
      }
      case 'watchState':{
        if(!liveWatch || liveWatch.token!==msg.token || liveWatch.id!==state.activity?.id)break;
        if(liveWatch.unavailable===!!msg.unavailable)break;
        liveWatch.unavailable=!!msg.unavailable;
        showActivityHero();
        showActivityRow();
        break;
      }
      case 'ended':
        if(liveWatch?.token===msg.token&&liveWatch.id===state.activity?.id)finishActivity(false,true);
        break;
    }
  });
  pushSchedule();
}
