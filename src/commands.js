// Pure local parser. Dates and clock times follow the user's system time zone.
(() => {
  'use strict';
  const numeral = '[零〇一二两三四五六七八九十百千]+';
  const integer = '(?:\\d+|' + numeral + ')';
  const amount = '(?:\\d+(?:\\.\\d+)?|' + numeral + ')';
  const day = '(?:(?:\\d{4}年)?\\d{1,2}月\\d{1,2}[日号]?|(?:\\d{4}[-/])?\\d{1,2}[-/]\\d{1,2}|今天|今日|明天|明日|后天|(?:下|本|这)?(?:周|星期)[一二三四五六日天])';
  const period = '(?:凌晨|清晨|早上|早晨|上午|中午|下午|傍晚|晚上|夜里)';
  const clock = new RegExp(
    '(?:(?<day>' + day + ')\\s*)?(?:(?<period>' + period + ')\\s*)?(?<hour>' + integer + ')\\s*' +
    '(?::\\s*(?<min>\\d+)(?:\\s*:\\s*(?<sec>\\d+))?' +
    '|[点时]钟?(?:(?<quarter>半|一刻|三刻)|\\s*(?<minute>' + integer + ')分|' +
    '(?<bare>' + integer + ')(?![\\d零〇一二两三四五六七八九十百千号楼室人组秒对]))?' +
    '(?:\\s*(?<second>' + integer + ')秒)?)', 'g'
  );
  const duration = new RegExp(
    '(?<amount>' + amount + '|半)\\s*(?:个\\s*)?(?<half>半)?\\s*' +
    '(?<unit>小时半?|钟头半?|刻钟|分钟|分(?!析|享|组|配|类|工|数|支|期|发)|秒钟?|hours?\\b|mins?\\b|seconds?\\b|[hms](?![a-z]))', 'gi'
  );
  const fail = error => ({ ok: false, error });
  const oneTime = () => fail('一次请只设置一个时间。');
  const needTitle = () => fail('再写上要做的事，例如「写周报 30 分钟」。');
  const invalidClock = () => fail('请检查时间，例如「下午 3 点半」或「15:30」。');

  function number(text) {
    if (!text) return 0;
    if (text === '半') return 0.5;
    if (/^\d/.test(text)) return Number(text);
    const digits = text.replace(/两/g, '二').replace(/〇/g, '零')
      .replace(/[零一二三四五六七八九]/g, c => '零一二三四五六七八九'.indexOf(c));
    if (/^\d+$/.test(digits)) return Number(digits);
    const match = /^(?:([1-9])千0?)?(?:([1-9])百0?)?(?:([1-9]?)十)?([0-9])?$/.exec(digits);
    if (!match) return NaN;
    const [, thousands, hundreds, tens, ones] = match;
    return (thousands || 0) * 1000 + (hundreds || 0) * 100 +
      (tens === '' ? 1 : tens || 0) * 10 + Number(ones || 0);
  }

  function task(before, after, timer) {
    const tidy = value => value.replace(/^[\s，。、,;；:：!！?？]+|[\s，。、,;；:：!！?？]+$/g, '');
    const prefix = /^(?:麻烦你?|请你?|帮我|给我|为我|我?接下来(?:要|会(?!议))?|从现在开始|我?现在开始|我?现在要?|我打算|我计划(?!表|书)|我准备要|我想要?|我要|我需要|我将要?|我会|提醒我|叫我|通知我|记得提醒我|设置(?:一个)?(?:提醒|倒计时)|开始(?:一个)?倒计时|倒计时|任务是|任务为|计时|定时提醒|提醒一下我|到时候提醒我)/;
    const clean = part => {
      let text = tidy(part);
      while (prefix.test(text)) text = tidy(text.replace(prefix, ''));
      return text;
    };
    let left = clean(before).replace(/(?:时间为|时长为?|持续|用时|倒计时|计时|定在|设在|安排在|提醒时间为?|提醒我|定时|在|于)$/,'');
    if (timer) left = left.replace(/(?:^|[，,；;、\s])时间$/, '').replace(/^等$/, '')
      .replace(/(.+?)\s*(?:持续做|做|花|工作了)$/, '$1');
    if (/^(?:要|我|用|花|要做|开始|设置(?:一个)?|设个|请在|定个|提醒|到|从|在|于|定|计)$/.test(left)) left = '';
    let right = tidy(after).replace(/^(?:之后|以后|过后|后|的时候|时(?=提醒)|的倒计时|的提醒(?=$|[，,、\s]))/, '');
    right = clean(right).replace(/^(?:要|开始)(?=.{2,})/, '');
    if (/^(?:时间到(?:了)?|到时|到时候|然后)?(?:再)?(?:提醒我(?:一下)?|叫我|通知我|提醒|倒计时|计时|一下)$/.test(right)) right = '';
    if (left === '做') return right ? '做' + right : '';
    return tidy([tidy(left), tidy(right)].filter(Boolean).join(' '));
  }

  function alarm(text, match, now) {
    const g = match.groups;
    let before = text.slice(0, match.index);
    const after = text.slice(match.index + match[0].length);
    if (/^\s*[:：]\s*\d|^[分秒钟点]/.test(after) || /[\d:./-]$/.test(before)) return invalidClock();
    let dateLabel = g.day;
    // Also accept 「明天提醒我九点开会」.
    const separate = new RegExp('^((?:(?:请|提醒我|记得|通知我|叫我|帮我|我要|我需要|在)\\s*)*)(' + day + ')(?!的)\\s*[,，]?\\s*').exec(before);
    if (separate) {
      if (dateLabel) return oneTime();
      dateLabel = separate[2];
      before = separate[1] + before.slice(separate[0].length);
    }
    if (new RegExp(day + '\\s*$').test(before) || /(?:上|下)(?:周|星期)$/.test(before)) return oneTime();
    if (Array.from((before + ' ' + after).matchAll(duration)).length) return oneTime();
    let h = number(g.hour);
    const m = g.quarter ? ({ 半: 30, 一刻: 15, 三刻: 45 })[g.quarter] : number(g.min || g.minute || g.bare);
    const s = number(g.sec || g.second);
    if (!(h < 24 && m < 60 && s < 60) || (g.min && g.min.length > 2) || (g.sec && g.sec.length > 2)) return invalidClock();
    if (g.period) {
      if (/下午|傍晚|晚上|夜里/.test(g.period)) {
        if (h === 0) return invalidClock();
        if (h < 12) h += 12;
        else if (h === 12 && g.period !== '下午') h = 0;
      } else if (g.period === '中午') {
        if (h === 1 || h === 2) h += 12;
        if (h < 11 || h > 14) return invalidClock();
      } else if (h > 12) return invalidClock();
      else if (g.period === '凌晨' && h === 12) h = 0;
    }
    const target = new Date(now);
    let dayOffset = 0;
    let implicitWeek = false;
    if (dateLabel) {
      if (/^\d/.test(dateLabel)) {
        const parts = dateLabel.match(/\d+/g).map(Number);
        const year = parts.length === 3 ? parts.shift() : target.getFullYear();
        const [month, date] = parts;
        target.setFullYear(year, month - 1, date);
        if (target.getFullYear() !== year || target.getMonth() !== month - 1 || target.getDate() !== date)
          return fail('这个日期不存在，请检查月份和日期。');
      } else if (/周|星期/.test(dateLabel)) {
        const dow = '一二三四五六日'.indexOf(dateLabel.slice(-1).replace('天', '日'));
        dayOffset = dow - ((target.getDay() + 6) % 7);
        if (dateLabel.startsWith('下')) dayOffset += 7;
        implicitWeek = /^(周|星期)/.test(dateLabel);
      } else if (dateLabel.startsWith('明')) dayOffset = 1;
      else if (dateLabel === '后天') dayOffset = 2;
    }
    target.setDate(target.getDate() + dayOffset);
    target.setHours(h, m, s, 0);
    if (target <= now) {
      if (dateLabel && !implicitWeek) return fail('这个时间已经过了，请改成将来的时间。');
      target.setDate(target.getDate() + (implicitWeek ? 7 : 1));
    }
    const title = task(before, after, false);
    return title ? { ok: true, kind: 'alarm', title, dueAt: target.getTime() } : needTitle();
  }

  function timer(text, matches, now) {
    let total = 0;
    let end = matches[0].index;
    let previous = Infinity;
    for (const part of matches) {
      if (!/^[\s,，、又和]*$/.test(text.slice(end, part.index))) return oneTime();
      const { amount, unit, half } = part.groups;
      const scale = /小时|钟头|^h/i.test(unit) ? 3600 : unit === '刻钟' ? 900 : /^分|^m/i.test(unit) ? 60 : 1;
      if (scale >= previous) return oneTime();
      if ((half && (scale !== 3600 || unit.endsWith('半'))) || (amount === '半' && (half || unit.endsWith('半'))))
        return fail('请检查时长，例如「一个半小时」。');
      const fraction = half || unit.endsWith('半') ? 0.5 : 0;
      total += (number(amount) + fraction) * scale * 1000;
      previous = scale;
      end = part.index + part[0].length;
    }
    const durationMs = Math.round(total);
    const before = text.slice(0, matches[0].index);
    if (/[-+./:]\s*$/.test(before) || !(durationMs >= 1000) || !Number.isFinite(new Date(now + durationMs).getTime()))
      return fail('请输入有效的时长，最短 1 秒。');
    const title = task(before, text.slice(end), true);
    return title ? { ok: true, kind: 'timer', title, durationMs } : needTitle();
  }

  globalThis.parseOfficeCommand = function parseOfficeCommand(text, nowMs = Date.now()) {
    const input = String(text ?? '').trim()
      .replace(/[０-９：．－＋]/g, ch => String.fromCharCode(ch.charCodeAt(0) - 65248))
      .replace(/半\s*个\s*钟(?!头)/g, '半个小时')
      .replace(/([今明])([早晚])(?![上晨])/g, '$1天$2上');
    if (!input) return fail('写下要做的事和时间。');
    if (input.length > 300) return fail('指令太长，请简短描述一件事和一个时间。');
    if (/每(?:隔|天|日|周|星期|月|个工作日|个?小时|\d+(?:分钟|秒))|工作日每天/.test(input))
      return fail('目前只支持单次提醒，请指定一个时间。');
    const clocks = Array.from(input.matchAll(clock));
    if (clocks.length > 1) return oneTime();
    if (clocks.length) return alarm(input, clocks[0], nowMs);
    const intervals = Array.from(input.matchAll(duration));
    if (intervals.length) return timer(input, intervals, nowMs);
    return fail('请写上时长或时间，例如「30 分钟」或「明天 9:00」。');
  };
})();
