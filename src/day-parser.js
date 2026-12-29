// A local, date-independent parser. Keep one source fragment per editable preview row.
function parseDayPlan(text) {
  'use strict';
  const result = [];
  const zh = '零〇一二两三四五六七八九十';
  const num = '(?:[0-9]{1,4}|[' + zh + ']{1,4})';
  const period = '(?:凌晨|清晨|早晨|早上|上午|中午|午后|下午|傍晚|晚上|夜间|夜里|早|晚)';
  const pm = /^(下午|午后|傍晚|晚|晚上|夜间|夜里)$/;
  const point = '[点时]钟?(?:半|一刻|三刻|[ ]*' + num + '分|' + num + '(?![' + zh + '0-9号组楼室人对年月日台套份万次个篇张本段页项元]))?';
  const explicit = num + '[ ]*(?::[ ]*\\d{1,4}(?::\\d+)?|' + point + ')';
  const sep = '(?:[~～〜—–−﹣-]+|到|至|\\t+)';
  const unit = /^(?:小时|分钟|[年月日号天层楼册页份万元项个次人秒台章段组版套程])/;
  // A bare hour is only useful in an interval. Bare numeric pairs in prose (Q1-2, 3-5页) are not times.
  const pattern = new RegExp('(?<![0-9./])(?<![0-9]:)(?:(' + period + ')[ ]*)?(' + explicit + '|' + num + '(?=[ ]*' + sep + '[ ]*(?:' + period + ')?[ ]*' + num + '))' +
    '(?:[ ]*(' + sep + ')[ ]*(' + period + ')?[ ]*(' + explicit + '|' + num + '))?', 'g');
  const date = /(?:今天|今日|明天|明日|明早|今晚|明晚|后天|昨天|昨日|(?:上|本|这|下)?(?:周|星期)[一二三四五六日天]|(?:\d{4}年)?\d{1,2}月\d{1,2}[日号]?|\d{4}[./-]\d{1,2}[./-]\d{1,2}|(?:^|\s)\d{1,2}\/\d{1,2}(?=$|\s))/;
  const normalize = s => s.replace(/[０-９：－～．]/g,c=>String.fromCharCode(c.charCodeAt(0)-65248)).replace(/[　\u00a0]/g,' ');
  const border = s => s.replace(/^[\s,，、。；;|｜]+|[\s,，、。；;|｜]+$/g,'');
  const stripList = s => s.replace(/^(?:[-*•·●▪☐✓]|[（(【[]\s*[一二三四五六七八九十\d０-９]{1,3}\s*[)）\]】]|[一二三四五六七八九十\d０-９]{1,3}(?:[、)）]|[.．](?!\d)|[.．](?=\d{1,2}[:：点时])))\s*/,'');
  const clean = s => border(s).replace(/^[：:|｜→\s]+|[：:|｜→\s]+$/g,'').trim();
  const prep = s => clean(stripList(s.trim())).replace(/^(?:然后|接着|之后|再来|随后|接下来|再|请在|等到|从|到|在|于|安排在|时间为|我打算|我要|我准备|我计划|计划|提醒我|先)+$/,'');
  const number = s => {
    if (!s) return 0;
    if (/^\d+$/.test(s)) return +s;
    const parts=s.replace(/两/g,'二').replace(/〇/g,'零').replace(/[零一二三四五六七八九]/g,c=>'零一二三四五六七八九'.indexOf(c));
    if (/^\d{1,2}$/.test(parts)) return +parts;
    const tens=/^([1-9])?十(\d)?$/.exec(parts);
    return tens ? +(tens[1]||1)*10 + +(tens[2]||0) : NaN;
  };
  function clock(s,periodLabel,from,fromPeriod) {
    const fields=s.replace(/[ 钟分]/g,'').split(/[:点时]/);
    if (fields.length>2 || fields.some(p=>/^\d{3,}$/.test(p))) return '';
    let h=number(fields[0]);
    const m=({'半':30,'一刻':15,'三刻':45})[fields[1]] ?? number(fields[1]);
    if (!Number.isFinite(h+m) || h>24 || m>59) return '';
    if (pm.test(periodLabel)) {
      if (!h) return '';
      if (h<12) h+=12;
      else if(h===12 && /^(晚上|晚|夜间|夜里)$/.test(periodLabel)) h=24;
    } else if(periodLabel==='中午') {
      if(h===1||h===2)h+=12;
      if(h<11||h>14)return '';
    } else if(periodLabel) {
      if(h>12)return '';
      if(periodLabel==='凌晨'&&h===12)h=0;
    } else if(from && (fromPeriod || !s.includes(':'))) {
      const first=+from.slice(0,2);
      if(h>=1 && h<=11 && (first>=12 || (first>=10 && h<=3))) h+=12;
      if(h===12 && first>=18) h=24;
    }
    if(h===24 && (!from || m!==0))return '';
    return String(h).padStart(2,'0')+':'+String(m).padStart(2,'0');
  }
  function scan(original) {
    const s=normalize(original);
    const tokens=[];
    for(const m of s.matchAll(pattern)) {
      const [,p,a,separator,q]=m;
      let b=m[5],left=m.index,right=left+m[0].length;
      const bareA=!/[:点时]/.test(a), bareB=b&&!/[:点时]/.test(b);
      if (bareA && bareB && !p && !q) {
        if (left>0 && !/\s{2}$/.test(s.slice(Math.max(0,left-2),left))) continue;
        if (unit.test(s.slice(right).trimStart()) || s[right]==='-') continue;
      }
      // “9点到3号会议室” has a destination, not an end time.
      const destination=bareB && !bareA && unit.test(s.slice(right));
      if (destination) {
        right=left+m[0].indexOf(separator);
        b='';
      }
      const start=clock(a,p),end=b?clock(b,q,start||'00:00',p):'';
      let error=!start?'请检查开始时间。':b&&!end?'请检查结束时间。':'';
      const rest=s.slice(right);
      if ((bareB && /^:/.test(rest)) || /^[:][0-9]|^\d|^[点时分秒](?!间|析|享|工|配|类|组)/.test(rest) ||
        (!destination && /^\s*(?:[~～—–-]+|至|到)\s*(?:\d|$)/.test(rest))) error='请检查时间段的写法。';
      if (/[\[【（(]/.test(s[left-1]||'') && /[\]】）)]/.test(s[right]||'')){left--;right++;}
      const leadingDate=/(?:今天|今日|明天|明日|后天|昨天|昨日|(?:上|本|这|下)?(?:周|星期)[一二三四五六日天])\s*$/.exec(s.slice(tokens.at(-1)?.right??0,left));
      if (leadingDate) left-=leadingDate[0].length;
      else if (/^(?:明早|今晚|明晚)$/.test(s.slice(left-1,left+1))) left--;
      tokens.push({left,right,start,end,error,hasDate:date.test(s.slice(left,right)),
        startWord:a,endWord:b,startPeriod:p,endPeriod:q});
    }
    return tokens;
  }
  // “下午两点开会，三点交表” shares a period. Only a real time token can
  // establish it; words like “下午茶” in a title must not affect later rows.
  let previousPM;
  function continuePeriod(token,error) {
    const previous=previousPM;
    previousPM=null;
    if (error) return;
    const {startWord,endWord,startPeriod,endPeriod}=token;
    if (!pm.test(endPeriod || startPeriod)) {
      if (!previous || startPeriod || endPeriod || !/[点时]/.test(startWord) ||
          endWord?.includes(':') || token.start<'01:00' || token.start>='12:00') return;
      const start=clock(startWord,'下午');
      const end=endWord ? clock(endWord,'',start) : '';
      if (start<=previous.start || start<previous.end || (endWord && end<=start)) return;
      token.start=start;
      token.end=end;
    }
    if (!token.end || token.end>token.start) previousPM=token;
  }
  function row(raw,title,token={}) {
    raw=border(raw);
    if(!raw)return;
    title=clean(title).replace(/^(?:请)?(?:提醒我|通知我|叫我|我要|我准备|我打算)(?=.)/,'').trim();
    let error=token.error||'';
    if (token.hasDate || date.test(normalize(token.prefix??raw))) error='请核对日期，并按所选日期仅填写时间和事项。';
    else if(!token.start && !error)error='没有识别到时间，请补充。';
    else if(!title && !error)error='请补充事项名称。';
    continuePeriod(token,error);
    result.push({raw,title,start:token.start||'',end:token.end||'',error});
  }
  function piece(input) {
    let s=border(input);
    if(!s)return;
    const body=stripList(s),prefix=s.length-body.length;
    const list=scan(body).map(t=>({...t,left:t.left+prefix,right:t.right+prefix}));
    if (!list.length) return row(s,body);
    const before=prep(s.slice(0,list[0].left));
    const after=clean(s.slice(list[list.length-1].right));
    const titleFirst=!!before && !after;
    for(let i=0;i<list.length;i++) {
      const t=list[i];
      const begin=titleFirst ? (list[i-1]?.right??0) : (i===0?0:t.left);
      const end=titleFirst?t.right:(list[i+1]?.left??s.length);
      t.prefix=s.slice(begin,t.left);
      const left=prep(s.slice(begin,t.left)).replace(/(?:安排在|定在|时间为|从|在|于)$/,'');
      let right=clean(s.slice(t.right,end));
      if(i+1<list.length) right=right.replace(/(?:接下来|然后|之后|接着|随后|接下来再|再从|再到|再|从)$/,'');
      row(s.slice(begin,end),[clean(left),clean(right)].filter(Boolean).join(' '),t);
    }
  }
  // Commas inside a task stay there unless another time expression starts the next entry.
  const hardBreak=/[\n；;]|[ \t,，、]+(?=[一二三四五六七八九十\d０-９]{1,3}[、.．)）]\s*(?:[早上中下晚午夜凌]|[\d０-９]{1,2}[：:点时]))/;
  const source=String(text??'').replace(/\r\n?/g,'\n').replace(/。/g,'\n\n');
  for (const line of source.split(hardBreak)) {
    if (!line.trim()) previousPM=null;
    let block='';
    const parts=line.split(/([,，、|｜]+)/);
    for(let i=0;i<parts.length;i+=2) {
      const part=parts[i],separator=parts[i-1]||'';
      const next=scan(stripList(part.trim()));
      if (block.trim() && next.length && !/^\s*[一二三四五六七八九十\d０-９]{1,3}\s*$/.test(block) &&
          (scan(block).length || prep(block))) {
        piece(block);block=part;
      } else block+=separator+part;
    }
    piece(block);
  }
  return result;
}

if (typeof module!=='undefined' && module.exports) module.exports=parseDayPlan;
