function petPrefs(value) {
  const name=typeof value?.name==='string'?value.name.trim().slice(0,10):'';
  return {enabled:value?.enabled!==false,name:name||'小铃'};
}
let petFloating,petMini=null,petIcon='',petWaveUntil=0,petWaveText='',petHello=0;
function petNext(items,isHeld) {
  let next=null;
  for(const item of items) {
    if(item.status!=='running' || isHeld(item))continue;
    if(!next || item.dueAt<next.dueAt)next=item;
  }
  return next;
}
function petCall(item,group) {
  if(group)return '行程有更新啦！';
  if(item?.snoozed)return '再提醒你一下～';
  if(item?.report?.summaryOnly && !item.report.schedule?.length)return '活动结束啦！';
  if(item?.report)return '接下来做这件事吧';
  if(item?.plan?.phase==='end')return '这项到时间啦！';
  if(item?.plan?.phase==='start')return item.plan.end<=Date.now()?'这项已结束啦':'该开始啦！';
  return '叮铃，时间到啦！';
}
function petInteract() {
  const phrases=['收到你的摸摸啦！','伸个懒腰吧～','记得喝口水呀。','我在，放心忙吧！'];
  petWaveText=phrases[petHello++%phrases.length];
  petWaveUntil=Date.now()+2700;
  drawPet();
}
function petSituation(now) {
  const next=petNext(state.items,held),paused=state.items.find(t=>t.status==='paused');
  const active=state.activity, name=state.pet.name;
  let pose='idle',say='我来帮你看时间～',heading=name+' 在陪你',title='还没有安排',detail='到时间我会摇铃提醒你。';
  if(next) {
    heading=name+'  ·  下一项';
    title=next.title;
    detail=next.kind==='timer'?'剩余 '+asClock(remaining(next,now)):atTime(next.dueAt,true)+' 提醒';
    say=next.kind==='timer'?'安心专注，我帮你计时。':'下次提醒 · '+atTime(next.dueAt);
    if(next.snoozed)say='好，一会儿再叫你。';
  } else if(paused) {
    pose='sleep';say='暂停一下，等你回来。';
    title=paused.title;detail='已暂停 · 剩余 '+asClock(paused.left);
  }
  if(active) {
    pose='idle';
    say=heldTasks().length?'安排已暂停，等你回来。':'活动结束时我来提醒你。';
    heading=name+'  ·  活动中';
    title=active.name;
    detail='已用时 '+asClock(Math.floor((now-active.started)/1000)*1000);
    if(next)detail+='\n另有提醒 · '+atTime(next.dueAt,true);
  }
  if(now<petWaveUntil) {pose='wave';say=petWaveText;heading=name;title=petWaveText;}
  if(dialog==='alert'||dialog==='pet-test') {
    pose='ring';heading=name+'  ·  '+$('pet-call').textContent;
    title=$('dialog-title').textContent;
    detail=$('dialog-desc').textContent;
    if(!$('agenda-summary').hidden)detail+='\n'+$('agenda-summary').querySelector('strong').textContent;
  }
  return {pose,say,heading,title,detail};
}
function petPose(node,pose) {
  if(node.dataset.pose!==pose)node.dataset.pose=pose;
}
function drawPet(now=Date.now()) {
  if(!petFloating)return;
  const home=$('pet-home'),enabled=state.pet.enabled;
  if(home.hidden===enabled)home.hidden=!enabled;
  const settings=$('pet-settings');
  settings.toggleAttribute('data-off',!enabled);
  if(!enabled){petFloating.close();return;}
  const info=petSituation(now);
  if(!planVisible() && dialog!=='alert' && dialog!=='pet-test') {
    petPose($('pet-touch').querySelector('.sj-pet-sprite'),info.pose);
    setText($('pet-says'),info.say);
    $('pet-touch').title='摸摸'+state.pet.name;
  }
  if(petMini)drawPetMini(info);
}
function drawPetDialog() {
  const settings=dialog==='pet-settings',preview=dialog==='pet-test';
  const ringing=(dialog==='alert' && state.pet.enabled)||preview;
  $('pet-options').hidden=$('pet-cover').hidden=!settings;
  $('pet-scene').hidden=!ringing;
  $('dialog-symbol').hidden=dialog!=='alert'||ringing;
  if(settings) {
    $('pet-name').value=state.pet.name;
    refreshPetSettings();
  }
  if(ringing) {
    const item=preview?null:state.items.find(t=>t.id===selectedDue);
    setText($('pet-who'),state.pet.name+(preview?' · 预览':''));
    setText($('pet-call'),petCall(item,!!item?.plan && $('dialog-title').textContent!==item.title));
    petWaveUntil=0;
  }
  drawPet();
}
function refreshPetSettings() {
  const enabled=state.pet.enabled,available=petFloating.available(),floating=petFloating.isOpen();
  const tip=$('pet-tip');
  tip.removeAttribute('data-error');
  setText($('pet-cover-name'),state.pet.name);
  $('pet-enable').setAttribute('aria-checked',String(enabled));
  $('pet-window').disabled=!enabled||!available;
  setText($('pet-window-label'),floating?'关闭小窗':available?'打开小窗':'暂不支持');
  const demo=$('dialog-actions').firstElementChild;
  if(demo) demo.disabled=!enabled;
  if(winHost) {
    setText($('pet-window-label'),floating?'隐藏桌宠':'显示桌宠');
    setText(tip,!enabled?'已切换为普通提醒，提示音和桌面通知仍按原设置工作。':floating?
      '小铃可独立运行。单击互动，双击打开时笺，右键管理应用连接。':'小铃已收起，到点时仍会出现在提醒卡里。');
    return;
  }
  setText(tip,!enabled?'已切换为普通提醒。提示音和桌面通知仍按原设置工作。':
    !available?'这个浏览器暂不支持悬浮小窗。桌宠仍会在网页里提醒你。可用电脑上的 Chrome 试试。':
    floating?'小窗已开启，可拖到屏幕上方便查看的位置。请保持原网页打开。':
    '打开小窗后，切到其他软件也能看到桌宠和提醒。请保持原网页打开。');
}
function petSettings() {
  openDialog('pet-settings','桌宠设置','',[
    ['预览提醒','secondary',petPreview],
    ['完成','primary',closeDialog]
  ]);
}
function petPreview() {
  if(!state.pet.enabled || dialog==='alert')return;
  openDialog('pet-test','起来活动一下','这是提醒预览，不会添加到行程。',[
    ['返回设置','secondary',()=>{stopSound();petSettings();}],
    ['知道了','primary',closeDialog]
  ]);
  ring(true);
}
function mountPetMini(win) {
  const doc=win.document;
  doc.documentElement.lang='zh-CN';
  doc.title='时笺 · 桌宠';
  const style=doc.createElement('style');style.textContent=document.getElementById('sj-pet-theme').textContent;
  doc.head.append(style);
  doc.body.className='sj-companion';
  const add=(parent,tag)=>parent.appendChild(doc.createElement(tag));
  const main=add(doc.body,'main'),touch=add(main,'button'),sprite=add(touch,'span');
  touch.type='button';touch.setAttribute('aria-label','摸摸桌宠');touch.onclick=petInteract;
  sprite.className='sj-pet-sprite';sprite.setAttribute('aria-hidden','true');
  const body=add(main,'aside'),heading=add(body,'small'),title=add(body,'strong'),detail=add(body,'p'),actions=add(body,'footer');
  title.setAttribute('aria-live','polite');
  const view={doc,main,sprite,heading,title,detail,actions,touch,buttons:[]};
  petMini=view;
  drawPetMini(petSituation(Date.now()));
  return ()=>{if(petMini===view)petMini=null;};
}
function drawPetMini(info) {
  const view=petMini;
  if(!view)return;
  const alert=info.pose==='ring';
  petPose(view.sprite,info.pose);
  setText(view.heading,info.heading);setText(view.title,info.title);setText(view.detail,info.detail);
  view.main.dataset.ringing=String(alert);
  view.touch.disabled=alert;
  const buttons=alert?[...$('dialog-actions').children]:[];
  if(view.buttons.length===buttons.length && view.buttons.every((el,i)=>el===buttons[i]))return;
  view.buttons=buttons;
  view.actions.replaceChildren();
  for(const source of buttons) {
    const b=view.doc.createElement('button');b.type='button';
    b.textContent=source.textContent==='5 分钟后再提醒'?'稍后 5 分钟':source.textContent;
    b.onclick=()=>{
      // Decisions are owned by the original alarm, including grouped plan alerts.
      if(petMini===view && (dialog==='alert'||dialog==='pet-test') && source.parentNode===$('dialog-actions') && !source.disabled)source.click();
    };
    view.actions.append(b);
  }
}
function preparePetIcon() {
  // Render the bell pose at notification-icon size from the same bundled sprite sheet.
  try {
    const sheet=new Image();
    sheet.onload=()=>{
      try {
        const c=document.createElement('canvas');c.width=c.height=128;
        const ctx=c.getContext('2d'),w=sheet.naturalWidth/2,h=sheet.naturalHeight/2;
        ctx.imageSmoothingQuality='high';ctx.drawImage(sheet,0,h,w,h,0,0,128,128);
        petIcon=c.toDataURL('image/png');
      }catch{}
    };
    sheet.src=document.getElementById('sj-pet-theme').textContent.match(/url\("([^"]+)"\)/)[1];
  }catch{}
}
function petNotification() {
  return state.pet.enabled?{title:state.pet.name+' · 时间到了',icon:petIcon||undefined}:{title:'时笺 · 时间到了'};
}
function initPet() {
  petFloating=winHost?windowsPet():createPetWindow({
    mount:mountPetMini,
    onChange(){if(dialog==='pet-settings')refreshPetSettings();drawPet();},
    onError(message){
      if(dialog!=='pet-settings'){if(dialog!=='alert')toast(message);return;}
      $('pet-tip').setAttribute('data-error','');setText($('pet-tip'),message);
    }
  });
  on('pet-settings',petSettings);
  on('pet-touch',petInteract);
  on('pet-enable',()=>{
    state.pet.enabled=!state.pet.enabled;
    drawPet();refreshPetSettings();save();
  });
  on('pet-window',()=>{if(state.pet.enabled)petFloating.toggle();});
  $('pet-name').oninput=()=>{
    state.pet.name=petPrefs({name:$('pet-name').value}).name;
    setText($('pet-cover-name'),state.pet.name);
    drawPet();save();
  };
  $('pet-name').onblur=()=>{$('pet-name').value=state.pet.name;};
  $('pet-name').onkeydown=e=>{if(!e.isComposing && e.key==='Enter'){e.preventDefault();closeDialog();}};
  if(!embedded&&!winHost)preparePetIcon();
}
