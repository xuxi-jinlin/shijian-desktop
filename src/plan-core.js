const dayRules=(()=>{
  const two=n=>String(n).padStart(2,'0');
  const dateKey=d=>[d.getFullYear(),two(d.getMonth()+1),two(d.getDate())].join('-');
  function dayAt(offset,now=Date.now()){
    const d=new Date(now);d.setDate(d.getDate()+offset);return dateKey(d);
  }
  function readHeader(source,now=Date.now()) {
    let text=source.trim().replace(/^(?:我的)?(?:全天行程|整天行程|每日行程|日程安排|行程安排|今日待办|行程|日程|计划)[ \t]*[：:\n][\s]*/,'');
    text=text.replace(/^([今明])([早晚])(?:上)?(?=\s*[零〇一二两三四五六七八九十\d０-９])/,(_,day,period)=>day+'天'+period+'上');
    const match=/^(?:我(?:的)?|帮我安排|请安排|请帮我安排)?(今天|今日|明天|明日|后天|(?:\d{4}年)?\d{1,2}月\d{1,2}[日号]|\d{4}[-/.]\d{1,2}[-/.]\d{1,2}(?!\d))(?:的)?(?:[ \t]*(?:(?:工作|一天的?|全天|每日)?(?:行程安排|日程安排|工作安排|计划表|时间表|行程|日程|计划|待办|安排))(?:是这样的|如下|是)?)?[\s,，:：、。；;]*/.exec(text);
    if(!match) return {text,date:'',label:''};
    const label=match[1];
    let date;
    if(/^\d/.test(label)) {
      const numbers=label.match(/\d+/g).map(Number);
      const y=numbers.length===3?numbers.shift():new Date(now).getFullYear();
      const [m,d]=numbers;
      date=[y,two(m),two(d)].join('-');
      if(y<1000 || y>9999 || dateKey(new Date(y,m-1,d))!==date)
        return {text:source,date:'',label,error:'行程开头的日期不存在，请修改原文。'};
    } else date=dayAt(label.startsWith('明')?1:label==='后天'?2:0,now);
    return {text:text.slice(match[0].length),date,label};
  }
  function hhmm(text,end=false) {
    const normalized=String(text).trim().replace(/[０-９：]/g,c=>String.fromCharCode(c.charCodeAt(0)-65248));
    const m=/^(\d{1,2})(?::(\d{1,2}))?$/.exec(normalized)||/^(\d{1,2})(\d{2})$/.exec(normalized);
    if(!m) return '';
    const h=Number(m[1]),n=Number(m[2]||'0');
    if(n>59 || (h>23 && !(end && h===24 && n===0)))return '';
    return two(h)+':'+two(n);
  }
  const norm=title=>title.normalize('NFKC').replace(/\s+/g,'').toLowerCase();
  const signature=(title,start,end)=>JSON.stringify([norm(title),start,end||0]);
  function timeAt(day,slot) {
    if (!slot || !/^\d{4}-\d\d-\d\d$/.test(day)) return NaN;
    const d=new Date(day+'T00:00:00');
    if(dateKey(d)!==day) return NaN;
    const [h,m]=slot.split(':').map(Number);
    d.setHours(h,m,0,0);
    if(d.getHours()!==h%24 || d.getMinutes()!==m) return NaN;
    return d.getTime();
  }
  function overlap(a,b) {
    return a.start<(b.end || b.start+1) && b.start<(a.end || a.start+1);
  }
  function preview(rows,date,policy,existing,now=Date.now()) {
    const busy=[],keys=new Set();
    for(const old of existing) {
      if(old.status!=='running' || old.report) continue;
      const start=old.plan?.start || old.dueAt,end=old.plan?.end || 0;
      busy.push({title:old.title,start,end});
      keys.add(signature(old.title,start,end));
      if(old.plan?.key) keys.add(old.plan.key);
    }
    const results=rows.map((row,index)=>{
      const title=row.title.trim();
      const a=hhmm(row.start),b=hhmm(row.end,true);
      const start=timeAt(date,a),end=b?timeAt(date,b):0;
      const issue=(message,field,level='bad')=>({title,valid:false,checked:false,message,field,level});
      if(row.error) return issue(row.error+' 原文「'+row.raw+'」',!a?'start':!title?'title':'end');
      if(!title) return issue('请填写要做的事。','title');
      if(!a) return issue('请填写开始时间，例如 09:30。','start');
      if(!b && row.end.trim()) return issue('请检查结束时间，单个时间点可以留空。','end');
      if(!Number.isFinite(start)||!Number.isFinite(end)) return issue('请检查行程日期和时间。','start');
      if(end && end<=start) return issue('结束时间应晚于开始时间，午夜可填 24:00。','end');
      const ongoing=!!end && start<=now && end>now;
      if((end||start)<=now) return issue('时间已过，可更改日期或时间。',null,'off');
      if(ongoing && policy==='start') return issue('已开始，可改为结束时提醒。',null,'off');
      const key=signature(title,start,end);
      if(keys.has(key)) return issue('已有相同行程，不会重复添加。',null,'off');
      const phase=!end?'point':policy==='end'||ongoing?'end':'start';
      const dueAt=phase==='end'?end:start;
      const both=phase==='start' && policy==='both';
      return {valid:true,checked:row.wanted!==false,title,index,start,end,key,phase,both,dueAt,
        message:ongoing?'已开始，只在结束时提醒。':'',level:ongoing?'info':''};
    });
    const chosen=new Map();
    for(const r of results) {
      if(!r.valid || !r.checked)continue;
      if(chosen.has(r.key)) {
        r.valid=r.checked=false;r.level='off';r.message='与第 '+(chosen.get(r.key)+1)+' 项重复，已略过。';
      } else chosen.set(r.key,r.index);
    }
    const active=results.filter(r=>r.checked);
    for(const row of active) {
      const stored=busy.find(other=>overlap(row,other));
      const conflict=stored||active.find(other=>other!==row&&overlap(row,other));
      if(!conflict)continue;
      row.level='warn';
      row.message+=(stored?'与已有的':'与')+'「'+conflict.title+'」时间重叠。';
    }
    return results;
  }
  function makeItem(row,id) {
    return {id,title:row.title,kind:'alarm',status:'running',dueAt:row.dueAt,
      plan:{start:row.start,end:row.end,phase:row.phase,both:row.both,key:row.key}};
  }
  function shift(t,elapsed) {
    t.dueAt+=elapsed;
    if(t.plan) {
      t.plan.start+=elapsed;
      if(t.plan.end)t.plan.end+=elapsed;
    }
  }
  function needsEnd(t,now) {
    return !!(t.plan?.both && t.plan.phase==='start' && t.plan.end>now);
  }
  function acknowledge(t,now) {
    if(needsEnd(t,now)) {
      t.dueAt=t.plan.end;
      t.plan.phase='end';
      delete t.snoozed;
    } else {
      t.status='done'; t.doneAt=now;
    }
  }
  return {readHeader,dayAt,hhmm,timeAt,preview,makeItem,shift,needsEnd,acknowledge};
})();
if(typeof module!=='undefined' && module.exports)module.exports=dayRules;
