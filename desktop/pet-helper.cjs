'use strict';

// The tab chooser and its authenticated loopback protocol are shared with 时笺.
// Keep the stand-alone copy's branding and instructions specific to 小铃, and
// hash the exact text a browser parses after CRLF normalization.
const fs = require('node:fs');
const path = require('node:path');
const { createHash } = require('node:crypto');
let html = fs.readFileSync(path.join(__dirname, 'tab-helper.html'), 'utf8')
  .replace(/\r\n?/g, '\n')
  .replace(/时笺/g, '小铃')
  .replace(/，或手动结束活动/g, '')
  .replace('查看活动状态，必要时手动结束', '查看联动状态，必要时重新选择标签页')
  .replace('可以切回目标网页继续使用。', '请保留这个辅助页，切回目标网页继续使用。')
  .replace('请勿选择整个窗口或屏幕。', '仅共享目标标签页，监视期间请保持此辅助页打开。')
  .replace(/#137e6c|#147e6c/g, '#7353ba')
  .replace(/#0e685a/g, '#5b3b9b')
  .replace(/#f2f7f5/g, '#f5f3fb')
  .replace(/#ecf7f2|#edf5f2/g, '#f1edfc')
  .replace(/#183d38|#163c36|#27594f/g, '#40305d');
for (const tag of ['script', 'style']) {
  const parts = html.match(new RegExp('<' + tag + '>([\\s\\S]*?)</' + tag + '>', 'g'));
  if (!parts || parts.length !== 1) throw Error('Missing or duplicate ' + tag + ' block');
  const payload = parts[0].slice(tag.length + 2, -(tag.length + 3));
  const hash = createHash('sha256').update(payload).digest('base64');
  const csp = new RegExp("(" + tag + "-src 'sha256-)[^']+(')");
  if (!csp.test(html)) throw Error('Missing CSP hash for ' + tag);
  html = html.replace(csp, (_, before, after) => before + hash + after);
}
fs.writeFileSync(path.join(__dirname, 'pet-tab-helper.html'), html);
