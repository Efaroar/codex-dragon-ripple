'use strict';
// Reproduces the packaged 26.1023.6123.0 footer change: surface no longer has
// inset-x-0; _surface_18hic_2 now owns logical inset-inline:var(--padding-toolbar).
// Read-only source evidence: app-initial-b0cd131b9dba.js $ei footer component,
// app-initial-161052524772.css, app-shared-398c891a59df.css. Synthetic UI only.
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),crypto=require('crypto');
const {chromium}=require('playwright');
const [out,renderer]=process.argv.slice(2);fs.mkdirSync(out,{recursive:true});
const source=fs.readFileSync(renderer,'utf8');
const report={passed:false,checks:[],clientVersion:'26.1023.6123.0',actualCodexStarted:false,
 sourceSha256:crypto.createHash('sha256').update(source).digest('hex')};
const check=(name,actual,expected=true)=>{assert.deepEqual(actual,expected,name);report.checks.push(name)};
let browser;
// These positioning and utility declarations are the actual packaged rules.
const nativeFooter=`._background_18hic_2{top:calc(var(--spacing,.25rem) * -8)}
._surface_18hic_2{margin-top:calc(var(--spacing,.25rem) * 8);inset-inline:var(--padding-toolbar)}
[data-thread-footer-background] ._surface_18hic_2{top:var(--thread-footer-background-offset);margin-top:0}
.bg-surface{background-color:var(--color-surface)}.pointer-events-none{pointer-events:none}
.absolute{position:absolute}.bottom-0{bottom:0}.z-0{z-index:0}.inset-x-0{inset-inline:0}`;
const deadline=setTimeout(()=>{if(browser)void browser.close()},25000);
(async()=>{
 browser=await chromium.launch({executablePath:process.env.CHROME_BIN,headless:true});
 const page=await browser.newPage({viewport:{width:1000,height:700}});await page.route('**/*',r=>r.abort());
 for(const theme of ['light','dark']){
  const bg=theme==='light'?'#ffffff':'#1d1e2c',elevated=theme==='light'?'#f2f2f2':'#343646';
  await page.setContent(`<html><head><style>${nativeFooter}
   :root{--spacing:4px;--padding-toolbar:24px;--color-surface:${bg};--color-surface-elevated-secondary:${elevated};color:${theme==='light'?'#222':'#eee'}}
   html,body,#root,#shell,main,._WorkspaceContent_azz1c_2{width:100%;height:100%;margin:0}
   #shell,main{background:var(--color-surface)}#background{position:absolute;inset:0;z-index:-20;background:linear-gradient(130deg,#7398b4,#ccd9e6 50%,#9988aa)}
   #thread-footer{position:absolute;bottom:0;width:100%;height:128px}#composer{position:relative;z-index:10;margin:auto;width:560px;height:112px;box-sizing:border-box;padding:12px;border-radius:20px;border:1px solid #aaa6;background:var(--composer-layout-surface-background,var(--color-surface-elevated-secondary));backdrop-filter:var(--composer-layout-surface-backdrop-filter,none)}
   textarea{box-sizing:border-box;width:100%;height:60px;resize:none;background:transparent;color:inherit;border:0}#label{position:absolute;top:45%;left:38%;font:22px sans-serif}
   #keep{position:relative;z-index:20;width:40px;height:16px}
  </style></head><body><div id="root"><div id="background"></div><div id="shell" data-app-shell-frame>
  <main class="_MainContentSurface_azz1c_2" data-app-shell-main-surface="default"><div class="_WorkspaceContent_azz1c_2">
   <div id="label">Wallpaper / 输入区适配测试</div>
   <div id="unrelated" aria-hidden="true" class="pointer-events-none absolute z-0 bottom-0 bg-surface"></div>
   <div id="thread-footer" data-thread-scroll-footer="true">
    <div id="paint" aria-hidden="true" class="_background_18hic_2 _surface_18hic_2 pointer-events-none absolute z-0 bottom-0 bg-surface"></div>
    <div id="composer" class="_ComposerLayoutRoot_1q7o3_2" data-composer-surface-variant="default"><textarea aria-label="Synthetic input"></textarea><button id="send">Test button</button></div>
    <div id="keep" class="bg-surface">UI</div>
   </div>
  </div></main></div></div></body></html>`);
  const native=await page.locator('#paint').evaluate(n=>({color:getComputedStyle(n).backgroundColor,rect:n.getBoundingClientRect().toJSON(),events:getComputedStyle(n).pointerEvents}));
  check(theme+' native strip is opaque',native.color,theme==='light'?'rgb(255, 255, 255)':'rgb(29, 30, 44)');
  check(theme+' install',(await page.evaluate(source)).code,'installed');
  check(theme+' current layout recognized',(await page.evaluate(()=>__codexDragonWallpaperV1.status())).layoutSupported);
  await page.evaluate(()=>document.documentElement.setAttribute('data-codex-dragon-background','v1'));
  await page.screenshot({path:path.join(out,theme+'-wallpaper.png')});
  const painted=await page.locator('#paint').evaluate(n=>({color:getComputedStyle(n).backgroundColor,rect:n.getBoundingClientRect().toJSON(),events:getComputedStyle(n).pointerEvents}));
  report[theme]={native,painted};
  check(theme+' updated footer is transparent',painted.color,'rgba(0, 0, 0, 0)');
  check(theme+' keeps exact native positioning',painted.rect,native.rect);
  check(theme+' retains click-through decoration',painted.events,'none');
  check(theme+' glass composer retained',await page.locator('#composer').evaluate(n=>getComputedStyle(n).backgroundColor.includes('/ 0.6)')));
  check(theme+' actual UI child remains opaque',await page.locator('#keep').evaluate(n=>getComputedStyle(n).backgroundColor),native.color);
  check(theme+' unrelated decoration remains native',await page.locator('#unrelated').evaluate(n=>getComputedStyle(n).backgroundColor),native.color);
  await page.locator('textarea').fill('输入、点击和布局保持正常');check(theme+' typing',await page.locator('textarea').inputValue(),'输入、点击和布局保持正常');
  await page.evaluate(()=>document.getElementById('send').onclick=()=>window.testClicked=true);await page.locator('#send').click();check(theme+' button',await page.evaluate(()=>window.testClicked));
  await page.evaluate(()=>document.getElementById('paint').removeAttribute('aria-hidden'));
  check(theme+' visible content excluded',await page.locator('#paint').evaluate(n=>getComputedStyle(n).backgroundColor),native.color);
  await page.evaluate(()=>{const n=document.getElementById('paint');n.setAttribute('aria-hidden','true');n.classList.remove('pointer-events-none')});
  check(theme+' interactive content excluded',await page.locator('#paint').evaluate(n=>getComputedStyle(n).backgroundColor),native.color);
  await page.evaluate(()=>{const n=document.getElementById('paint');n.classList.add('pointer-events-none','inset-x-0')});
  check(theme+' previous footer layout still supported',await page.locator('#paint').evaluate(n=>getComputedStyle(n).backgroundColor),'rgba(0, 0, 0, 0)');
  await page.evaluate(()=>{document.getElementById('paint').classList.remove('inset-x-0');document.querySelector('main').setAttribute('data-thread-footer-background','');document.querySelector('main').style.setProperty('--thread-footer-background-offset','10px')});
  check(theme+' floating input offset preserves wallpaper',await page.locator('#paint').evaluate(n=>getComputedStyle(n).backgroundColor),'rgba(0, 0, 0, 0)');
  await page.evaluate(()=>{document.documentElement.removeAttribute('data-codex-dragon-background');__codexDragonWallpaperV1.dispose()});
  check(theme+' removal restores original strip',await page.locator('#paint').evaluate(n=>getComputedStyle(n).backgroundColor),native.color);
 }
 report.passed=true;console.log(JSON.stringify({passed:true,checks:report.checks.length}));
})().catch(e=>{report.error=e.stack;console.error(e.message);process.exitCode=1})
 .finally(async()=>{clearTimeout(deadline);if(browser)await browser.close();fs.writeFileSync(path.join(out,'results.json'),JSON.stringify(report,null,2))});
