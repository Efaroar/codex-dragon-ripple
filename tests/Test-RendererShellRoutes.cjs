'use strict';
// Offline semantic shell fixtures. No official application, account, or chat is read.
// node Test-RendererShellRoutes.cjs result.json ambient.mp4 [renderer.js]
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),crypto=require('crypto');
const {chromium}=require('playwright');
const [output,media,sourcePath=path.resolve(__dirname,'..','renderer.js')]=process.argv.slice(2);
if(!output||!media)throw Error('Provide output and packaged ambient media paths');
const source=fs.readFileSync(sourcePath,'utf8');
const hostSource=fs.readFileSync(path.resolve(__dirname,'..','wallpaper-host-src','WallpaperSession.cs'),'utf8');
const hostObservationMatch=/const string LayoutObservation="((?:\\.|[^"\\])*)";/.exec(hostSource);
if(!hostObservationMatch)throw Error('Missing fixed host layout observation');
const hostObservation=JSON.parse('"'+hostObservationMatch[1]+'"');
const report={passed:false,checks:[],sourceSha256:crypto.createHash('sha256').update(source).digest('hex'),networkBlocked:true,actualCodexStarted:false};
const check=(n,a,e=true)=>{assert.deepEqual(a,e,n);report.checks.push(n);};
const auditNames=['FrameCount','ActiveFrameCount','AnyMainCount','ActiveAnyMainCount','PageSurfaceFrameCount','LayoutTokenValid','PageLayoutTokenValid','FrameHashMatches','PageSurfaceFlag','DirectRowCount','DecorationCount','DecorationValid','ComposerCount','ComposerAmbiguous'];
function audit(s){return Object.fromEntries(auditNames.map(name=>[name,s['layoutAudit'+name]]));}
function boundedAudit(s){const keys=Object.keys(s).filter(key=>key.startsWith('layoutAudit'));check('Only fixed audit keys '+report.checks.length,keys.sort(),auditNames.map(name=>'layoutAudit'+name).sort());check('Only bounded numeric audit values '+report.checks.length,Object.values(audit(s)).every(v=>Number.isInteger(v)&&v>=-1&&v<=129));}
const composer='<div id="composer" class="_ComposerLayoutRoot_test2_8" data-composer-surface-variant="default"><textarea></textarea><button id="send">Send</button></div>';
const main='<main id="main" class="_MainContentSurface_test_2" data-app-shell-main-surface="default"><div class="_WorkspaceContent_test_2">'+composer+'</div></main>';
const shell='<div id="root"><div id="frame" class="_Layout_test_2 _PageSurfaceLayout_test_2" data-app-shell-frame="true" data-app-shell-page-surface="true"><div id="bar" class="_ApplicationMenuTopBar_test_2">Menu</div><div id="row" data-app-shell-workspace-row="true"><div id="decoration" class="_PageSurface_test_2" aria-hidden="true"></div><aside id="app-shell-sidebar" class="_LeftPanel_test_2"><nav data-app-navigation-rail>Navigation</nav></aside><section id="home">'+composer+'</section></div></div></div>';
const css='html,body,#root,#frame{width:1000px;height:700px;margin:0}#frame{background:#202020}#row{height:650px;position:relative}#decoration{position:absolute;inset:0;background:#202020;pointer-events:none}#home{position:relative;padding:80px 120px}#composer{position:relative;background:var(--composer-layout-surface-background,#343646);backdrop-filter:var(--composer-layout-surface-backdrop-filter,none)}:root{--color-surface:#1d1e2c;--color-surface-elevated-secondary:#343646;color:#fff}';
let browser;const started=Date.now();const deadline=setTimeout(()=>{if(browser)void browser.close();},27000);
(async()=>{
 browser=await chromium.launch({executablePath:process.env.CHROME_BIN||path.join(process.env.ProgramFiles,'Google/Chrome/Application/chrome.exe'),headless:true,timeout:5000,args:['--disable-background-networking','--disable-component-update','--no-first-run']});
 const context=await browser.newContext({viewport:{width:1000,height:700}});await context.route('**/*',r=>r.abort());const page=await context.newPage(),errors=[];page.on('pageerror',e=>errors.push(String(e)));page.setDefaultTimeout(2500);
 const status=()=>page.evaluate(()=>__codexDragonWallpaperV1.status());
 async function setup(mutate=null,html=shell){await page.setContent('<html><head><style>'+css+'</style></head><body>'+html+'</body></html>');if(mutate)await page.evaluate(mutate);const installed=await page.evaluate(source);check('Install '+report.checks.length,installed.ok);return status();}
 // 26.1117 keeps the shell data attributes but removed its CSS-module class names.
 const discussion='<div data-app-shell-page-surface="true" data-app-shell-unified-tab-strip="false"><div><main id="newMain" data-codex-history-swipe-page="true" data-app-shell-main-surface="default"><div id="content"><div data-app-shell-main-content-layout="thread-edge-scroll" data-app-shell-right-panel-full-width="false"><div data-thread-scroll-footer="true"><div id="footerPaint" class="pointer-events-none absolute z-0 bottom-0 bg-surface" aria-hidden="true"></div>'+composer.replace('_ComposerLayoutRoot_test2_8','ComposerLayoutRoot-XCKS7O')+'</div></div></div></main></div></div>';
 const utilityShell='<div id="root"><div id="frame" data-app-shell-frame="true" data-app-shell-page-surface="true" data-app-shell-application-menu-bar="true"><div data-app-shell-workspace-row="true"><div data-app-shell-workspace="true"><div id="decoration" aria-hidden="true" data-app-shell-surface-backing="true"></div>'+discussion+'</div></div></div></div>';
 const paint=()=>document.head.append(Object.assign(document.createElement('style'),{textContent:'#newMain,#content::before,#footerPaint{background:white}#content::before{content:""}'}));
 check('Utility shell conversation recognized',(await setup(paint,utilityShell)).layoutSurfaceKind,'main');
 await page.evaluate(()=>document.documentElement.setAttribute('data-codex-dragon-background','v1'));
 for(const id of ['newMain','decoration','footerPaint'])check('Transparent utility shell '+id,await page.locator('#'+id).evaluate(n=>getComputedStyle(n).backgroundColor),'rgba(0, 0, 0, 0)');
 check('Workspace pseudo-element cleared',await page.locator('#content').evaluate(n=>getComputedStyle(n,'::before').backgroundColor),'rgba(0, 0, 0, 0)');
 check('Utility shell composer glass',await page.locator('#composer').evaluate(n=>getComputedStyle(n).backgroundColor.includes('/ 0.6)')));
 await page.evaluate(()=>{
   const footer=document.querySelector('[data-thread-scroll-footer]'),wrapper=document.createElement('div');
   wrapper.id='footerParent';wrapper.className='pointer-events-none absolute inset-x-0 z-20';wrapper.style.backgroundColor='white';
   footer.before(wrapper);wrapper.append(footer);
   const focus=document.createElement('div');focus.setAttribute('data-thread-focus-mode','true');footer.append(focus);
 });
 check('Focus mode footer parent transparent',await page.locator('#footerParent').evaluate(n=>getComputedStyle(n).backgroundColor),'rgba(0, 0, 0, 0)');
 check('Ambiguous workspace rejected',(await setup(()=>document.querySelector('#newMain').append(document.querySelector('#content').cloneNode(true)),utilityShell)).layoutSupported,false);
 check('Missing semantic main signature rejected',(await setup(()=>document.querySelector('#newMain').removeAttribute('data-codex-history-swipe-page'),utilityShell)).layoutSupported,false);
 const home=utilityShell.replace(discussion,composer);
 check('Utility home recognized',(await setup(null,home)).layoutSurfaceKind,'frame');
 check('Utility home without inert backing rejected',(await setup(()=>document.querySelector('#decoration').removeAttribute('aria-hidden'),home)).layoutSupported,false);
 // 26.1204 mounts its main pane in the workspace body under a compact-gutter page.
 const currentDiscussion = `
   <div data-app-shell-page-surface="true" data-app-shell-compact-page-gutter="false">
     <main id="newMain" data-codex-history-swipe-page="true" data-app-shell-main-surface="default">
       <div id="content" class="workspaceBody-Ln0n19">
         <div id="pane" data-app-shell-workspace-layout="thread-edge-scroll" data-app-shell-main-pane="true"
              data-app-shell-inline-titlebar="true" data-app-shell-right-panel-full-width="false">
           <div id="currentFooter" class="footer-A8ZvKV pointer-events-none absolute inset-x-0 z-20 bottom-0">
             <div data-thread-scroll-footer="true">
               <div class="thread-composer-column">
                 <div data-pip-obstacle="thread-footer">
                   ${composer.replace('_ComposerLayoutRoot_test2_8', 'ComposerLayoutRoot-XCKS7O')}
                 </div>
               </div>
             </div>
           </div>
         </div>
       </div>
     </main>
   </div>`;
 const currentShell = utilityShell.replace(discussion, currentDiscussion)
   .replace('id="frame"', 'id="frame" data-app-shell-feature-navigation="true"');
 check('26.1204 recognizes the active conversation', (await setup(paint, currentShell)).layoutSurfaceKind, 'main');
 await page.locator('#codex-dragon-file-v1').setInputFiles(media);
 check('26.1204 attaches the packaged video', (await page.evaluate(() => __codexDragonWallpaperV1.attach())).ok);
 await page.waitForFunction(() => {
   const state = __codexDragonWallpaperV1.status();
   return state.firstFrameConfirmed && state.wallpaperApplied && state.stageVisible;
 }, undefined, { timeout: 10000 });
 check('26.1204 decoded video has dimensions', (await status()).videoWidth > 0);
 for (const id of ['newMain', 'decoration']) {
   check('26.1204 clears paint on ' + id, await page.locator('#' + id).evaluate(n => getComputedStyle(n).backgroundColor), 'rgba(0, 0, 0, 0)');
 }
 await page.evaluate(() => {
   document.querySelector('[data-pip-obstacle="thread-footer"]').setAttribute('data-thread-focus-mode', 'true');
   const rule = document.createElement('style');
   rule.textContent = '#currentFooter:has([data-thread-focus-mode]){background-color:white}';
   document.head.append(rule);
 });
 check('26.1204 full-width focus footer stays transparent', await page.locator('#currentFooter').evaluate(n => getComputedStyle(n).backgroundColor), 'rgba(0, 0, 0, 0)');
 check('26.1204 workspace pseudo-element transparent', await page.locator('#content').evaluate(n => getComputedStyle(n, '::before').backgroundColor), 'rgba(0, 0, 0, 0)');
 check('26.1204 composer retains glass', await page.locator('#composer').evaluate(n => getComputedStyle(n).backgroundColor.includes('/ 0.6)')));
 await page.locator('textarea').fill('Current layout');
 check('26.1204 composer accepts text', await page.locator('textarea').inputValue(), 'Current layout');
 await page.evaluate(() => __codexDragonWallpaperV1.dispose());

 check('26.1204 recognizes a pane without optional workspace mode or titlebar',
   (await setup(() => {
     const pane = document.getElementById('pane');
     pane.removeAttribute('data-app-shell-workspace-layout');
     pane.removeAttribute('data-app-shell-inline-titlebar');
   }, currentShell)).layoutSupported);
 const noBacking = () => {
   document.getElementById('frame').setAttribute('data-app-shell-page-surface', 'false');
   document.querySelector('[data-app-shell-compact-page-gutter]').setAttribute('data-app-shell-page-surface', 'false');
   document.getElementById('decoration').remove();
   const style = document.createElement('style');
   style.textContent = '#newMain,#content::before{background-color:white}#content::before{content:""}';
   document.head.append(style);
 };
 check('26.1204 recognizes a page without optional backing', (await setup(noBacking, currentShell)).layoutSupported);
 await page.evaluate(() => document.documentElement.setAttribute('data-codex-dragon-background', 'v1'));
 check('26.1204 clears opaque workspace with no backing', await page.locator('#content').evaluate(n => getComputedStyle(n, '::before').backgroundColor), 'rgba(0, 0, 0, 0)');
 const rejectedCurrentLayouts = [
   ['duplicate main panes', () => { const pane = document.getElementById('pane'); pane.after(pane.cloneNode()); }],
   ['pane outside the workspace', () => document.getElementById('root').append(document.querySelector('[data-app-shell-compact-page-gutter]'))],
   ['interactive backing', () => document.getElementById('decoration').removeAttribute('aria-hidden')]
 ];
 for (const [label, mutate] of rejectedCurrentLayouts) {
   check('26.1204 rejects ' + label, (await setup(mutate, currentShell)).layoutSupported, false);
 }
 // 26.1212 combines the row and workspace. The page still has a surface flag
 // but no compact-gutter attribute. The app paints behind both the row and input.
 const mergedPage = currentDiscussion
   .replace('data-app-shell-compact-page-gutter="false"', 'id="page"')
   .replace('data-pip-obstacle="thread-footer"', 'data-pip-obstacle="thread-footer" data-thread-composer-backdrop="true"')
   .replace('<textarea>', '<textarea data-composer-body>');
 const mergedShell = `<div id="root">
   <div id="frame" data-app-shell-frame="true" data-app-shell-page-surface="true" data-app-shell-application-menu-bar="false">
     <div id="row" data-app-shell-workspace-row="true" data-app-shell-workspace="true">
       <div id="decoration" aria-hidden="true" data-app-shell-surface-backing="true"></div>
       ${mergedPage}
     </div>
   </div>
 </div>`;
 const mergedPaint = () => {
   const sheet = document.createElement('style');
   sheet.textContent = `
     #newMain, #row, #content::before { background-color: white }
     #content::before { content: "" }
     #frame { background-image: linear-gradient(white, white) }
     #currentFooter::before { content: ""; background: linear-gradient(transparent, white) }
     #currentFooter::after { content: ""; background-color: white }
   `;
   document.head.append(sheet);
 };
 const mergedState = await setup(mergedPaint, mergedShell);
 check('26.1212 recognizes the combined workspace, reason ' + mergedState.layoutReason, mergedState.layoutSurfaceKind, 'main');
 await page.locator('#codex-dragon-file-v1').setInputFiles(media);
 check('26.1212 attaches real video', (await page.evaluate(() => __codexDragonWallpaperV1.attach())).ok);
 await page.waitForFunction(() => {
   const state = __codexDragonWallpaperV1.status();
   return state.firstFrameConfirmed && state.wallpaperApplied && state.stageVisible && state.mediaTimeMs > 0;
 }, undefined, { timeout: 10000 });
 const paintValue = (id, pseudo, property) => page.locator('#' + id).evaluate(
   (node, args) => getComputedStyle(node, args.pseudo)[args.property], { pseudo, property });
 for (const id of ['row', 'newMain', 'decoration']) {
   check('26.1212 clears ' + id, await paintValue(id, null, 'backgroundColor'), 'rgba(0, 0, 0, 0)');
 }
 check('26.1212 menu frame gradient cleared', await paintValue('frame', null, 'backgroundImage'), 'none');
 check('26.1212 workspace paint cleared', await paintValue('content', '::before', 'backgroundColor'), 'rgba(0, 0, 0, 0)');
 check('26.1212 footer fade cleared', await paintValue('currentFooter', '::before', 'backgroundImage'), 'none');
 check('26.1212 footer base cleared', await paintValue('currentFooter', '::after', 'backgroundColor'), 'rgba(0, 0, 0, 0)');
 check('26.1212 glass input', (await paintValue('composer', null, 'backgroundColor')).includes('/ 0.6)'));
 await page.locator('textarea').fill('Combined workspace');
 check('26.1212 composer accepts text', await page.locator('textarea').inputValue(), 'Combined workspace');
 await page.evaluate(() => document.getElementById('composer').setAttribute('data-thread-footer-opaque', ''));
 check('26.1212 keeps explicit opaque overlay', await paintValue('currentFooter', '::before', 'backgroundImage') !== 'none');
 await page.evaluate(() => {
   window.firstVideo = document.querySelector('#codex-dragon-stage-v1 video');
   window.conversation = document.getElementById('page');
   window.conversation.remove();
 });
 check('26.1212 home route uses combined workspace', (await status()).layoutSurfaceKind, 'frame');
 check('26.1212 home backdrop clear', await paintValue('decoration', null, 'backgroundColor'), 'rgba(0, 0, 0, 0)');
 await page.evaluate(() => document.getElementById('row').append(window.conversation));
 await page.waitForFunction(() => __codexDragonWallpaperV1.status().stageVisible);
 check('26.1212 back to chat without replacing video', await page.evaluate(() =>
   __codexDragonWallpaperV1.status().layoutSurfaceKind === 'main' &&
   document.querySelector('#codex-dragon-stage-v1 video') === window.firstVideo));
 await page.evaluate(() => __codexDragonWallpaperV1.dispose());
 check('26.1212 restores row paint', await paintValue('row', null, 'backgroundColor'), 'rgb(255, 255, 255)');
 check('26.1212 supports a combined workspace without a backing', (await setup(() => {
   for (const id of ['frame', 'page']) document.getElementById(id).setAttribute('data-app-shell-page-surface', 'false');
   document.getElementById('decoration').remove();
 }, mergedShell)).layoutSupported);
 const invalidCombined = [
   ['missing inner page', () => document.getElementById('page').removeAttribute('data-app-shell-page-surface')],
   ['page outside the row', () => document.getElementById('frame').append(document.getElementById('page'))],
   ['duplicate rows', () => { const row = document.getElementById('row'); row.after(row.cloneNode()); }],
   ['nested workspace inside combined row', () => document.getElementById('row').insertAdjacentHTML('beforeend', '<div data-app-shell-workspace="true"></div>')],
   ['missing row marker', () => document.getElementById('row').removeAttribute('data-app-shell-workspace-row')],
   ['missing workspace marker', () => document.getElementById('row').removeAttribute('data-app-shell-workspace')],
   ['missing required backing', () => document.getElementById('decoration').remove()],
   ['interactive backing', () => document.getElementById('decoration').removeAttribute('aria-hidden')],
   ['duplicate panes', () => { const pane = document.getElementById('pane'); pane.after(pane.cloneNode()); }]
 ];
 for (const [label, mutate] of invalidCombined) {
   check('26.1212 rejects ' + label, (await setup(mutate, mergedShell)).layoutSupported, false);
 }
 check('Nested 26.1204 still requires a compact-gutter page', (await setup(() =>
   document.querySelector('[data-app-shell-compact-page-gutter]').removeAttribute('data-app-shell-compact-page-gutter'), currentShell)).layoutSupported, false);
 let s=await setup();check('Official frame route without conversation main supported',s.layoutSupported);check('Frame surface kind',s.layoutSurfaceKind,'frame');check('Frame reason',s.layoutReason,'ready');boundedAudit(s);check('Known frame audit evidence',audit(s),{FrameCount:1,ActiveFrameCount:1,AnyMainCount:0,ActiveAnyMainCount:0,PageSurfaceFrameCount:1,LayoutTokenValid:1,PageLayoutTokenValid:1,FrameHashMatches:1,PageSurfaceFlag:1,DirectRowCount:1,DecorationCount:1,DecorationValid:1,ComposerCount:1,ComposerAmbiguous:0});
 const observed=await page.evaluate(hostObservation);check('Actual host phase38 observation retains renderer kind',observed.layoutSurfaceKind,'frame');check('Actual host phase38 frame counters',[observed.layoutMainCount,observed.layoutActiveMainCount,observed.layoutFrameCount,observed.layoutActiveFrameCount,observed.layoutWorkspaceRowCount],[0,0,1,1,1]);check('Actual host phase45 audit fields survive observation',audit(observed),audit(s));
 await page.evaluate(()=>document.documentElement.setAttribute('data-codex-dragon-background','v1'));
 check('Audited inert page surface cleared',await page.locator('#decoration').evaluate(n=>getComputedStyle(n).backgroundColor),'rgba(0, 0, 0, 0)');
 await page.evaluate(()=>document.getElementById('decoration').className='_PageSurface_test_99');check('Changed decoration token stays supported',(await status()).layoutSupported);check('Changed decoration binding refreshed',await page.locator('#decoration').evaluate(n=>getComputedStyle(n).backgroundColor),'rgba(0, 0, 0, 0)');
 check('Frame composer keeps original glass alpha',await page.locator('#composer').evaluate(n=>getComputedStyle(n).backgroundColor.includes('/ 0.6)')));
 await page.locator('textarea').fill('Synthetic test');check('Typing preserved',await page.locator('textarea').inputValue(),'Synthetic test');await page.evaluate(()=>document.getElementById('send').onclick=()=>window.clicked=true);await page.locator('#send').click();check('Click preserved',await page.evaluate(()=>window.clicked));
 const malformed=[
 ['frame-token',()=>document.getElementById('frame').className='unknown'],
 ['frame-token',()=>document.getElementById('frame').setAttribute('data-app-shell-page-surface','false')],
 ['frame-token',()=>document.getElementById('frame').className='_Layout_test_2'],
 ['frame-shape',()=>document.getElementById('decoration').remove()],
 ['frame-shape',()=>document.getElementById('row').append(document.getElementById('decoration').cloneNode(true))],
 ['frame-shape',()=>document.getElementById('row').insertAdjacentHTML('beforeend','<main data-app-shell-main-surface="unknown"></main>')],
 ['frame-token',()=>document.getElementById('frame').className+=' _Layout_other_2'],
 ['frame-count',()=>document.getElementById('root').append(document.getElementById('frame').cloneNode(true))],
 ['frame-row',()=>document.getElementById('row').removeAttribute('data-app-shell-workspace-row')],
 ['frame-row',()=>document.getElementById('frame').append(document.getElementById('row').cloneNode(true))],
 ['frame-shape',()=>document.getElementById('decoration').className='_PageSurface_foreign_2'],
 ['frame-shape',()=>document.getElementById('decoration').removeAttribute('aria-hidden')],
 ['shell-shape',()=>document.getElementById('bar').className='_ApplicationMenuTopBar_foreign_2'],
 ['main-count',()=>document.getElementById('frame').setAttribute('data-app-shell-active-page','false')]
 ];
 for(const[reason,mutate]of malformed){s=await setup(mutate);boundedAudit(s);check('Reject '+reason+' '+report.checks.length,s.layoutSupported,false);check('Reason '+report.checks.length,s.layoutReason,reason);check('No marker '+report.checks.length,await page.evaluate(()=>document.documentElement.hasAttribute('data-codex-dragon-background')),false);}
 s=await setup(null,'<div id="root"><main><h1>Sign in</h1><button>Sign in</button></main></div>');check('Ordinary login main stays unsupported',s.layoutSupported,false);check('Ordinary login reason',s.layoutReason,'main-count');boundedAudit(s);check('No known frame count is zero',s.layoutAuditFrameCount,0);check('Unexamined token remains unknown',s.layoutAuditLayoutTokenValid,-1);check('Unexamined composer remains unknown',s.layoutAuditComposerCount,-1);
 s=await setup(()=>{const n=document.createElement('main');n.setAttribute('data-app-shell-main-surface','default');n.setAttribute('data-app-shell-active-page','false');n.className='unknown';document.getElementById('row').append(n);});check('Inactive cached main does not block active audited frame',s.layoutSurfaceKind,'frame');check('Inactive main still counted',s.layoutAuditAnyMainCount,1);check('Inactive main is not active',s.layoutAuditActiveAnyMainCount,0);
 s=await setup(()=>{const n=document.createElement('main');n.setAttribute('data-app-shell-main-surface','default');n.className='unknown';document.getElementById('row').append(n);});check('Malformed active main cannot fall through to frame',s.layoutSupported,false);check('Malformed active main reason preserved',s.layoutReason,'main-token');
 s=await setup(()=>{for(let i=0;i<128;i++)document.getElementById('root').append(document.getElementById('frame').cloneNode(true));});boundedAudit(s);check('Excess frames report cap',s.layoutAuditFrameCount,129);check('Unexamined excess active frames remain unknown',s.layoutAuditActiveFrameCount,-1);
 s=await setup(()=>document.getElementById('composer').className+=' _ComposerLayoutRoot_other_2');boundedAudit(s);check('Composer ambiguity explicitly reported',s.layoutAuditComposerAmbiguous,1);check('Composer count independently reported',s.layoutAuditComposerCount,1);
 await setup();await page.locator('#codex-dragon-file-v1').setInputFiles(media);check('Real packaged video attaches',(await page.evaluate(()=>__codexDragonWallpaperV1.attach())).ok);await page.waitForFunction(()=>__codexDragonWallpaperV1.status().stageVisible,{},{timeout:10000});
 await page.evaluate(()=>{window.savedVideo=document.querySelector('#codex-dragon-stage-v1 video');window.savedHome=document.getElementById('home').outerHTML;});
 for(let cycle=0;cycle<4;cycle++){
  await page.evaluate(html=>{document.getElementById('home').remove();document.getElementById('row').insertAdjacentHTML('beforeend',html);},main);
  s=await status();boundedAudit(s);check('Main branch frame audit remains unknown '+cycle,s.layoutAuditFrameCount,-1);check('Main route supported '+cycle,s.layoutSurfaceKind,'main');const hostMain=await page.evaluate(hostObservation);check('Actual host main route counters '+cycle,[hostMain.layoutSurfaceKind,hostMain.layoutMainCount,hostMain.layoutActiveMainCount,hostMain.layoutFrameCount,hostMain.layoutActiveFrameCount,hostMain.layoutWorkspaceRowCount],['main',1,1,1,1,1]);await page.waitForFunction(()=>__codexDragonWallpaperV1.status().stageVisible,{},{timeout:2500});
  check('Main and frame share decoder '+cycle,await page.evaluate(()=>document.querySelector('#codex-dragon-stage-v1 video')===window.savedVideo));
  await page.evaluate(()=>{document.getElementById('main').remove();document.getElementById('row').insertAdjacentHTML('beforeend',window.savedHome);});s=await status();check('Home route recovers '+cycle,s.layoutSurfaceKind,'frame');await page.waitForFunction(()=>__codexDragonWallpaperV1.status().stageVisible,{},{timeout:2500});
  check('Only one video '+cycle,await page.locator('#codex-dragon-stage-v1 video').count(),1);
 }
 await page.emulateMedia({contrast:'more'});check('Higher contrast retains native frame',await page.locator('#frame').evaluate(n=>getComputedStyle(n).backgroundColor),'rgb(29, 30, 44)');await page.emulateMedia({contrast:'no-preference'});
 await page.evaluate(()=>__codexDragonWallpaperV1.dispose());check('Dispose restores inert page paint',await page.locator('#decoration').evaluate(n=>getComputedStyle(n).backgroundColor),'rgb(32, 32, 32)');check('Dispose removes owned nodes',await page.locator('#codex-dragon-stage-v1,#codex-dragon-file-v1,#codex-dragon-style-v1').count(),0);check('No page errors',errors,[]);report.passed=true;
})().catch(e=>{report.error=String(e.stack||e);process.exitCode=1;}).finally(async()=>{clearTimeout(deadline);if(browser)await browser.close();report.elapsedMs=Date.now()-started;fs.writeFileSync(output,JSON.stringify(report,null,2));console.log(JSON.stringify({passed:report.passed,checks:report.checks.length,elapsedMs:report.elapsedMs,error:report.error}));});
