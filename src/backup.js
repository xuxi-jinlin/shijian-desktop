const backups=(()=>{
  const limit=8*1024*1024;
  function encode(state,now=Date.now()) {
    const items=state.items.filter(t=>!t.demo);
    const ids=new Set(items.map(t=>t.id));
    const activity=state.activity?{...state.activity,held:state.activity.held.filter(id=>ids.has(id))}:null;
    return JSON.stringify({format:'shijian-local',version:1,savedAt:now,items,activity,
      focus:ids.has(state.focus)?state.focus:null,preset:state.preset,pet:state.pet,sound:state.sound});
  }
  function decode(raw) {
    const fail=()=>{throw new Error('这份备份不完整或格式不正确，请选择时笺导出的 JSON 文件。');};
    const date=n=>Number.isFinite(n)&&n>0&&n<8.64e15;
    const duration=n=>Number.isFinite(n)&&n>=0&&n<8.64e15;
    const text=s=>typeof s==='string';
    const id=s=>text(s)&&/^[a-zA-Z0-9_-]{1,96}$/.test(s);
    if(!text(raw)||raw.length>limit)fail();
    let data;
    try {data=JSON.parse(raw);} catch {fail();}
    if(data?.format!=='shijian-local'||data.version!==1||!date(data.savedAt)||!Array.isArray(data.items))fail();
    const ids=new Set();
    const items=data.items.map(t=>{
      if(!id(t?.id)||ids.has(t.id)||!text(t.title)||!t.title.trim()||!date(t.dueAt)||
        !['timer','alarm'].includes(t.kind)||!['running','paused','done'].includes(t.status))fail();
      ids.add(t.id);
      const value={id:t.id,title:t.title,dueAt:t.dueAt,status:t.status,kind:t.kind};
      if(t.snoozed===true)value.snoozed=true;
      if(t.kind==='timer'){
        if(!duration(t.durationMs))fail();
        value.durationMs=t.durationMs;
      }
      if(t.status==='paused'){
        if(t.kind!=='timer'||!duration(t.left))fail();
        value.left=t.left;
      }
      if(t.status==='done'){
        if(!date(t.doneAt))fail();
        value.doneAt=t.doneAt;
      }
      if(t.plan){
        const p=t.plan;
        if(t.kind!=='alarm'||!date(p.start)||!text(p.key)||!['point','start','end'].includes(p.phase)||
          (p.phase==='point'?p.end!==0:!date(p.end)||p.end<=p.start))fail();
        value.plan={start:p.start,end:p.end,phase:p.phase,key:p.key,both:p.both===true};
      }
      if(t.report){
        const r=t.report;
        if(t.kind!=='alarm'||t.plan||!text(r.name)||!duration(r.elapsed)||!Array.isArray(r.schedule))fail();
        value.report={name:r.name,elapsed:r.elapsed,summaryOnly:r.summaryOnly===true,fromWindow:!!r.fromWindow,
          ...(r.fromTab===true&&r.fromWindow?{fromTab:true}:{}),
          ...(r.shared===true&&r.fromTab===true&&r.fromWindow?{shared:true}:{}),
          schedule:r.schedule.map(e=>{if(!text(e?.title)||!date(e.dueAt))fail();return {title:e.title,dueAt:e.dueAt};})};
      }
      return value;
    });
    let activity=null;
    if(data.activity){
      const a=data.activity;
      if(!id(a.id)||!text(a.name)||!text(a.title)||!date(a.started)||!Array.isArray(a.held)||!a.held.every(id))fail();
      // A browser's screen-sharing permission cannot be transferred with a file.
      activity={id:a.id,name:a.name,title:a.title,started:a.started,held:a.held.filter(k=>ids.has(k)),auto:false};
    }
    return {items,activity,focus:ids.has(data.focus)?data.focus:null,pet:data.pet,sound:data.sound!==false,
      preset:Number.isInteger(data.preset)&&data.preset>0&&data.preset<=999?data.preset:25};
  }
  function prepare(data,current,now=Date.now()){
    const seen=new Set(current.items.map(t=>t.id));
    const items=data.items.filter(t=>!seen.has(t.id));
    let activity=data.activity;
    if(activity && current.activity && current.activity.id!==activity.id)throw new Error('已有活动进行中。请先结束当前活动，再导入带活动的备份。');
    if(activity && current.activity)activity=null;
    if(activity)activity={...activity,held:activity.held.filter(id=>!seen.has(id))};
    const held=new Set(activity?.held||[]);
    const overdue=items.filter(t=>t.status==='running'&&!held.has(t.id)&&t.dueAt<=now).length;
    return {items,activity,overdue,fresh:!current.items.length&&!current.activity,skipped:data.items.length-items.length};
  }
  return {encode,decode,prepare,limit};
})();
if(typeof module!=='undefined'&&module.exports)module.exports=backups;
function initBackups() {
  const input=$('backup-file');
  $('backup').hidden=embedded;
  function info(message){
    openDialog('backup-info','导入提醒',message,[['知道了','primary',closeDialog]]);
  }
  on('backup',()=>{
    const total=state.items.filter(t=>!t.demo).length;
    openDialog('backup','备份与导入','当前有 '+total+' 条记录，包含已完成事项。\n可在时笺网页版和桌面版之间导入备份。文件包含事项原文，请妥善保管。',[
      ['返回','secondary',closeDialog],
      ['导入备份','secondary',()=>{input.value='';input.click();}],
      ['导出备份','primary',()=>{
        if(winHost){winHost.postMessage({type:'export',content:backups.encode(state)});closeDialog();return;}
        const file=new Blob([backups.encode(state)],{type:'application/json'});
        const url=URL.createObjectURL(file);
        const link=document.createElement('a'),d=new Date();
        link.href=url;link.download='时笺备份-'+dayKey(d)+'-'+pad(d.getHours())+pad(d.getMinutes())+pad(d.getSeconds())+'.json';
        link.hidden=true;root.append(link);link.click();link.remove();
        setTimeout(()=>URL.revokeObjectURL(url),30000);
        closeDialog();
      }]
    ]);
  });
  input.onchange=async()=>{
    const file=input.files?.[0];
    if(!file||dialog!=='backup')return;
    try {
      if(file.size>backups.limit)throw new Error('文件太大，请选择时笺导出的备份。');
      const raw=await file.text();
      if(dialog!=='backup')return;
      const data=backups.decode(raw),p=backups.prepare(data,state);
      if(!p.items.length&&!p.activity&&!p.fresh)return info('没有新的记录需要导入，当前提醒未改变。');
      const lines=['将添加 '+p.items.length+' 条记录。已有提醒会保留。'];
      if(p.skipped)lines.push('已跳过 '+p.skipped+' 条相同记录。');
      if(p.fresh)lines.push('同时恢复桌宠、提示音和专注时长。');
      if(p.activity)lines.push('活动「'+p.activity.name+'」将按手动结束模式恢复。');
      if(p.overdue)lines.push('其中 '+p.overdue+' 条已到时间，导入后会立即提醒。');
      openDialog('backup-apply','确认导入？',lines.join('\n'),[
        ['取消','secondary',closeDialog],
        ['确认导入','primary',()=>{
          const updated={...state,items:[...p.items,...state.items],activity:p.activity||state.activity};
          if(p.fresh)Object.assign(updated,{focus:data.focus,preset:data.preset,sound:data.sound,pet:petPrefs(data.pet)});
          // Check storage before changing live reminders. Existing records take priority.
          try{localStorage.setItem(key,JSON.stringify(updated));}
          catch{return info('无法保存，请检查可用空间和写入权限。原有记录未改变。');}
          state=updated;pushSchedule();
          historyOpen=false;closeDialog();unlockAudio();render();
          if(!dialog)toast('已导入 '+p.items.length+' 条记录');
        }]
      ]);
    }catch(e){if(dialog==='backup')info(e.message||'读取备份失败，当前记录未改变。');}
  };
}
