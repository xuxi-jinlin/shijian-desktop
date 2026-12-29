// Intent recognition only. The caller asks the user to confirm before changing a schedule.
function parseActivityCommand(text) {
  'use strict';
  const tidy = value => value.replace(/^[\s，,。！!？?、；;：:]+|[\s，,。！!？?、；;：:]+$/g, '');
  const raw = tidy(String(text ?? ''));
  if (!raw || raw.length > 300) return null;

  // Match a change to the whole agenda, not a single task and not a cancellation.
  const noun = '(?:安排|提醒|日程|计划|任务|事项|待办|闹钟|倒计时)';
  const agenda = '(?:(?:日程|提醒列表|计划)(?:中|里)的?)?(?:(?:所有|全部|原有|现有|原本|原来|当前|已有|已设|之前|已安排|接下来)(?:的)?)+(?:我(?:的)?)?' + noun;
  const delay = '(?:推迟|推后|暂停|顺延|延后|暂缓|往后推|往后延|延迟)';
  const delayRule = new RegExp('(?:先|并|同时|再|也|把|将|帮我|请|给我|我(?:的)?|都|一并|统统|全都)*' +
    '(?:' + delay + '(?:我(?:的)?)?' + agenda + '|' + agenda + '(?:全都|都|先|一起|统一|一并|全部|统统)*' + delay + '|' + noun + '(?:全都|都|全部|一并|统统)' + delay + ')');
  const noDelay = /(?:不用|无需|不要|别|不必|不想|不需要|不)(?:再|去|先|给我|帮我)?(?:把|将|推迟|暂停|顺延|延后|推后|延迟|暂缓)/;
  const ask = /(?:提醒(?:一下)?我?|通知(?:一下)?我?|提示(?:一下)?我?|叫我|告诉我)(?:一下)?/g;
  const time = /(?:[０-９\d零〇一二两三四五六七八九十百]+(?:\.\d+)?|半)个?(?:小时|分钟|秒|刻钟|钟头|点|时(?!间)|[:：][０-９\d])/;
  const end = /(?:结束|完成|打完|玩完|退出|关掉|关闭|散会|下课|下班|下线|完毕|完了|完(?:之后|以后|后|时)|[写吃做开看听读跑洗学练聊忙用]完)/;
  const scheduleQuestion = /^(?:我|接下来|接着|下一步|接下去|下一个|原先|原本|原来|之前|后面|之后|所有|全部|已安排|剩下|还|应该|该|要|需要|的|有|哪些)*(?:做什么(?:事|事情)?|做的事(?:情)?|做哪些事|做啥|干什么|干啥|什么安排|什么任务|安排(?:的事)?|计划|事项|待办|任务|日程|下一项(?:安排|任务)?|下一件事)(?:呢|啊|吧)?$/;
  const compact = s => s.replace(/\s/g, '');
  const fail = error => ({ok:false,error});
  let head = raw, title = '', hasAsk=false;
  // A word like “提醒” can itself be the object of “暂停所有提醒”.
  for (const match of raw.matchAll(ask)) {
    const part = compact(raw.slice(0,match.index));
    if (/提醒/.test(match[0]) && (/(?:所有|全部|原有|现有|原本|原来|当前|已有|已设|之前|已安排|接下来)的?$/.test(part) ||
        /^(?:全都|都|全部|一并|统统)/.test(raw.slice(match.index+2).trim()))) continue;
    if (!end.test(part) && !delayRule.test(part)) return null;
    head = raw.slice(0,match.index);
    hasAsk=true;
    title = tidy(raw.slice(match.index+match[0].length));
    break;
  }
  let source = compact(head);
  const explicit = delayRule.test(source) && !noDelay.test(source);
  const hasEnd = end.test(source);
  if (!hasEnd && !explicit) return null;
  if (time.test(source)) {
    const before = source.slice(0, source.search(time));
    // A timed task such as “写完报告 25 分钟” still belongs to the original timer.
    if (!hasAsk || !end.test(before) || !/(?:后|以后|之后|再|过|游戏)[，,]?$/.test(before)) return null;
    return fail('请先设置活动结束提醒，具体时间可以另设一条提醒。');
  }

  // Reduce introductory phrases before normalizing the activity name.
  source = tidy(source.replace(delayRule, ''));
  const clean = s => tidy(s).replace(/^(?:请你?|帮我|麻烦你?|在|等到|等|当|如果|我|先|现在|接下来|然后|准备|打算|想要?|要|去|开始|并且?|再|正在)+/, '')
    .replace(/(?:的?时候|之后|以后|过后|后|时|了|再|就|才|请你?|帮我|记得|马上|立刻|然后|到时候|到时)+$/, '');
  const parts = source.split(/[，,。；;、！!？?]/).map(clean).filter(Boolean);
  const current = parts.slice().reverse().find(s=>end.test(s) && !/^(?:结束|玩完|打完|完成|完毕|关掉|关闭|退出|下线)$/.test(s)) || parts[0] || '';
  let activity = '';
  if (/游戏|玩完|打完(?:这|一)?(?:把|局)/.test(current)) activity = '打游戏';
  else if (/^(?:开完会(?:议)?|开会|会议|会开完|散会)(?:结束|完成|完毕)?$/.test(current)) activity = '开会';
  else if (current==='下班') activity='上班';
  else if (current==='下课') activity='上课';
  else if (current && (hasEnd || explicit)) {
    activity = current
      .replace(/^(?:退出|关闭|关掉|完成|结束)/, '')
      .replace(/(?:结束|完毕|完成|关闭|退出|做完|用完|打完|玩完)$/, '')
      .replace(/^([写吃做开看听读跑洗学练聊忙用打])完了?/, '$1');
  }
  if (!activity || /^(?:玩|打|做|结束|完成|用|忙|关掉|关闭|退出|正在|这件事|事情|活动)$/.test(activity))
    return fail('请写上正在做的事，例如「等我打完游戏后提醒我写周报」。');
  if (activity.length>48) return fail('请简短描述正在进行的活动。');

  // “What’s next?” means resuming the existing agenda. Keep an explicit new task intact.
  let postpone=explicit;
  const extra = title.match(/^(.*?)[，,；;、\s]*(?:并且?|同时|以及|顺便|再)(.+)$/) ||
    title.match(/^(.+)[，,；;、]\s*(.+)$/);
  if (extra && delayRule.test(compact(extra[2])) && !noDelay.test(extra[2])) {
    postpone=true;
    title=tidy(extra[1]);
  }
  if (scheduleQuestion.test(compact(title))) {
    if (!noDelay.test(compact(head))) postpone=true;
    title='';
  }
  if (!title && !postpone) return fail('请补充活动结束后要做的事，例如「开完会提醒我发邮件」。');
  return {ok:true,activity,title,postpone};
}

if (typeof module !== 'undefined' && module.exports) module.exports = parseActivityCommand;
