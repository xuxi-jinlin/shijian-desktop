'use strict';
const fs=require('node:fs');
const path=require('node:path');
const source=name=>fs.readFileSync(path.join(__dirname,'src',name),'utf8').trim();
const asset=(file,type)=>'data:image/'+type+';base64,'+fs.readFileSync(path.join(__dirname,'src',file)).toString('base64');
const view=source('view.html').replace('<!--LAKE-->',()=>source('lake.svg'));
const css=['style.css','activity.css','plan.css','pet.css'].map(source).join('\n');
const spriteCSS=source('pet-sprite.css').replace('PET_SPRITES',()=>asset('pet-sprites.png','png'));
const desktop=process.argv[2]==='--desktop';
const app=['commands.js','activity-parser.js','day-parser.js','plan-core.js','icons.js','chime.js','notifications.js','activity.js','plan.js','pet-pip.js','pet.js','backup.js',...(desktop?['../desktop/bridge.js']:[]),'app.js'].map(source).join('\n\n');
function content(embedded) {
  return [
    '<style>',css,'</style>','<style id="sj-pet-theme">',spriteCSS,'</style>', view,'<script>','(()=>{','"use strict";',
    'const embedded = '+String(embedded)+';',app,'})();','</script>'
  ].join('\n');
}
const file=path.join(__dirname,desktop?'desktop/interface.html':'时笺办公提醒.html');
const logo=view.match(/<svg width="40"[\s\S]*?<\/svg>/)[0]
  .replace('<svg ','<svg xmlns="http://www.w3.org/2000/svg" ').replace('var(--sj-main)','#147e6c');
const html=[
  '<!DOCTYPE html>','<html lang="zh-CN">','<head>','<meta charset="utf-8">',
  '<meta name="viewport" content="width=device-width, initial-scale=1">',
  '<meta name="color-scheme" content="light dark">',
  '<meta http-equiv="Content-Security-Policy" content="default-src \'none\'; script-src \'unsafe-inline\'; style-src \'unsafe-inline\'; img-src data:; media-src data:; base-uri \'none\'; form-action \'none\'">',
  '<title>时笺 · 办公提醒</title>',
  '<link rel="icon" type="image/svg+xml" href="data:image/svg+xml;base64,'+Buffer.from(logo).toString('base64')+'">',
  '<style>html{color-scheme:light dark;background:light-dark(#f5f7f6,#101d1c)}body{margin:0}#sj-office{--sj-cursor:pointer}#sj-office #sj-overlay{position:fixed;align-items:flex-start;padding:16px;overflow:auto;overscroll-behavior:contain}#sj-office #sj-overlay .sj-dialog{margin:auto}body #sj-office #sj-toast{position:fixed}</style>',
  '</head>','<body>',content(false),'</body>','</html>'
].join('\n');
new Function(app);
fs.writeFileSync(file,html);
console.log(file,'·',Buffer.byteLength(html),'bytes');
if(desktop) {
  // Build the WebView2 resource without touching either standalone web release.
}else if(process.argv[2]==='--update-preview'){
  const legacy=path.join(__dirname,'时笺办公提醒（预览版）.html');
  const archived=path.join(__dirname,'tests','original-preview-20261217.html');
  if(fs.existsSync(legacy)&&!fs.existsSync(archived))fs.copyFileSync(legacy,archived,fs.constants.COPYFILE_EXCL);
  fs.writeFileSync(legacy,html.replace('提醒保存在当前浏览器。请保持本页打开，电脑休眠时提醒可能延迟。','预览版 · 可用「备份与导入」迁移到新版。请保持本页打开。'));
}else if(process.argv[2]){
  const target=path.resolve(process.argv[2]);
  fs.writeFileSync(target,content(true));
  console.log(target);
}
