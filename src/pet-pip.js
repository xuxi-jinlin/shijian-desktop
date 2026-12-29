// The browser owns positioning and closes the floating window with this tab.
function createPetWindow({mount,onChange,onError}) {
  let current=null;
  const suggestion='请用电脑上的 Edge 或 Chrome 打开时笺的本地网页再试。';
  const vanished='小窗刚打开就关闭了。若想让它保持悬浮，'+suggestion;
  const startupMs=1300;
  function available() {
    try {
      return !!window.isSecureContext && window.top===window &&
        typeof window.documentPictureInPicture?.requestWindow==='function';
    } catch {return false;}
  }
  function isOpen() {
    return !!current?.ready && !current.win.closed;
  }
  function shut(win) {
    try {if(win && !win.closed)win.close();} catch {}
  }
  function release(session,closeWindow) {
    if(current!==session)return;
    current=null;
    clearTimeout(session.timer);
    session.cancel();
    window.removeEventListener('pagehide',close);
    session.win?.removeEventListener('pagehide',session.hidden);
    session.win?.removeEventListener('pointerdown',session.touch);
    session.win?.removeEventListener('keydown',session.touch);
    try {session.dispose?.();} catch {}
    if(closeWindow)shut(session.win);
    if(session.ready)onChange(false);
  }
  function close() {
    if(current)release(current,true);
  }
  function failed(session,message) {
    if(session!==current)return;
    release(session,true);
    onError(message);
  }
  async function toggle() {
    if(current){close();return;}
    if(!available()) {
      onError('当前浏览器无法打开悬浮小窗，桌宠仍可在网页内提醒你。'+suggestion);
      return;
    }
    const session={win:null,ready:false};
    current=session;
    const cancelled=new Promise(resolve=>{session.cancel=resolve;});
    session.touch=()=>{session.interacted=true;};
    session.hidden=()=>{
      if(current!==session)return;
      const early=!session.interacted && Date.now()-session.openedAt<startupMs;
      release(session,false);
      if(early)onError(vanished);
    };
    window.addEventListener('pagehide',close);
    session.timer=setTimeout(()=>failed(session,'等待小窗打开超时。'+suggestion),8000);
    // Allow the click handler to settle even if the native request never does.
    // A late result is handled by request() and cannot replace a newer window.
    await Promise.race([request(session),cancelled]);
  }
  async function request(session) {
    try {
      // Keep the request in the button's original user activation.
      const win=await window.documentPictureInPicture.requestWindow({width:335,height:195});
      if(session!==current) {
        if(win!==current?.win)shut(win);
        return;
      }
      clearTimeout(session.timer);
      if(!win || win.closed)return failed(session,'未能打开悬浮小窗。'+suggestion);
      session.win=win;
      session.openedAt=Date.now();
      win.addEventListener('pagehide',session.hidden,{once:true});
      win.addEventListener('pointerdown',session.touch,{once:true});
      win.addEventListener('keydown',session.touch,{once:true});
      const dispose=mount(win);
      if(typeof dispose==='function')session.dispose=dispose;
      if(session!==current) {session.dispose?.();return;}
      if(win.closed)return failed(session,vanished);
      session.ready=true;
      // Some embedded webviews close their child without a pagehide event.
      session.timer=setTimeout(()=>{
        if(current!==session || !win.closed)return;
        if(session.interacted)release(session,false);
        else failed(session,vanished);
      },startupMs);
      onChange(true);
    } catch(error) {
      failed(session,(error?.name==='NotAllowedError' ?
        '浏览器未允许打开小窗。' :
        error?.name==='NotSupportedError' ?
          '浏览器已停用画中画。' :
          '暂时无法打开悬浮小窗。')+suggestion);
    }
  }
  return {available,isOpen,toggle,close};
}
if(typeof module!=='undefined' && module.exports)module.exports=createPetWindow;
