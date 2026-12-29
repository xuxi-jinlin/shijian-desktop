const winHost = !embedded && window.shijianDesktop === true && window.chrome?.webview;
let desktopMessage = null;
let stopChime = ()=>{};
let ringRequest = 0;

function stopSound() {
  ringRequest++;
  stopChime();
  stopChime=()=>{};
}
async function ring(preview=false) {
  stopSound();
  if (!state.sound) return;
  if (winHost) {
    if (preview) winHost.postMessage({type:'sample'});
    return; // Windows owns the alarm clock and sound, even while the app is minimized.
  }
  const request=ringRequest;
  unlockAudio();
  try {
    if(audio?.state==='suspended') await audio.resume();
    if(request===ringRequest && state.sound) stopChime=playOfficeChime(audio,preview);
  } catch {}
}
function desktopReady() {
  return !!winHost || (!embedded && 'Notification' in window && Notification.permission==='granted');
}
function drawDesktop() {
  $('desktop').hidden=embedded;
  $('desktop').setAttribute('aria-checked',String(!!state.desktop && desktopReady()));
}
function closeDesktopMessage() {
  if (!desktopMessage) return;
  desktopMessage.close();
  desktopMessage=null;
}
function pushSchedule() {
  if (!winHost) return;
  sendWindowsSchedule();
}
function applyDecision(t, later) {
  if (!t || t.status!=='running') return;
  if (dialog==='alert' && selectedDue===t.id) closeDialog();
  if (!later) {complete(t);return;}
  t.dueAt=Date.now()+minutes(5);t.snoozed=true;
  if (t.kind==='timer') {t.durationMs=minutes(5);state.focus=t.id;}
  historyOpen=false;
  commit();
}
function showDesktopMessage(t, info) {
  if (winHost || embedded || !state.desktop) return;
  if (!desktopReady()) {drawDesktop();return;}
  closeDesktopMessage();
  const fail=()=>{
    state.desktop=false;drawDesktop();save();
    setText($('note-text'),'浏览器未能发送桌面通知。请检查通知权限，页面内仍会正常提醒。');
  };
  try {
    const pet=petNotification();
    const message=new Notification(pet.title,{
      ...(pet.icon?{icon:pet.icon}:{}),
      body:t.title+'\n'+info,tag:'shijian-'+t.id,requireInteraction:true,silent:true,lang:'zh-CN'
    });
    desktopMessage=message;
    message.onclick=()=>{window.focus();message.close();};
    message.onclose=()=>{if(desktopMessage===message)desktopMessage=null;};
    message.onerror=fail;
  } catch {fail();}
}
async function toggleDesktop() {
  if (state.desktop && desktopReady()) {
    state.desktop=false;closeDesktopMessage();drawDesktop();save();
    toast('已关闭桌面提醒，仍会在时笺内提醒');
    return;
  }
  $('desktop').disabled=true;
  try {
    if (!winHost && 'Notification' in window && Notification.permission==='default') {
      await Notification.requestPermission();
    }
  } catch {} finally { $('desktop').disabled=false; }
  if (!desktopReady()) {
    state.desktop=false;drawDesktop();save();
    if (dialog==='alert') return;
    const blocked = 'Notification' in window && Notification.permission==='denied';
    openDialog('help','桌面提醒尚未开启',
      (blocked?'浏览器未允许发送通知。':'当前窗口无法启用系统通知。')+
      '请检查浏览器的通知权限。保持本页打开，仍可收到页面内的文字和声音提醒。',
      [['知道了','primary',closeDialog]]);
    return;
  }
  state.desktop=true;drawDesktop();save();
  toast(winHost?'已开启桌面提醒 · 可以最小化时笺':'已开启桌面提醒 · 请保持页面打开');
}
function initDesktop() {
  on('desktop',toggleDesktop);
  if (winHost) {
    initWindows();
  } else if (!embedded) {
    window.addEventListener('focus',drawDesktop);
    window.addEventListener('pagehide',closeDesktopMessage);
  }
}
