'use strict';
// Real composited screenshot regression, with one deliberately delayed source.
// Offline synthetic UI only; does not attach to or operate the running client.
const fs=require('fs'),path=require('path'),assert=require('assert/strict'),crypto=require('crypto');
const {chromium}=require('playwright'),sharp=require('sharp');
const [out,root,renderer]=process.argv.slice(2);fs.mkdirSync(out,{recursive:true});
const source=fs.readFileSync(renderer,'utf8'),manifest=JSON.parse(fs.readFileSync(path.join(root,'source/media-manifest.json')));
const media=['ambient-2k-144fps','particles-1440p48'].map(n=>path.join(root,manifest.files.find(f=>f.path.endsWith('dragon-wallpaper-'+n+'.mp4')).path));
const report={passed:false,checks:[],transitions:[],sourceSha256:crypto.createHash('sha256').update(source).digest('hex'),actualCodexStarted:false};
const check=(name,actual,expected=true)=>{assert.deepEqual(actual,expected,name);report.checks.push(name);};
let browser;const deadline=setTimeout(()=>{if(browser)void browser.close()},55000);
(async()=>{
 browser=await chromium.launch({executablePath:process.env.CHROME_BIN,headless:true});
 const page=await browser.newPage({viewport:{width:1000,height:700}});await page.route('**/*',r=>r.abort());page.setDefaultTimeout(8000);
 await page.setContent(`<html><head><style>:root{--color-surface:#1d1e2c}html,body,#root,main,#shell{height:100%;width:100%;margin:0}#shell,main{background:var(--color-surface)}</style></head><body><div id="root"><div id="shell" data-app-shell-frame><main class="_MainContentSurface_test_2" data-app-shell-main-surface="default"><div class="_WorkspaceContent_test_2"></div></main></div></div></body></html>`);
 await page.evaluate(()=>{
  window.choice=.9;Math.random=()=>choice;
  const native=window.setTimeout;
  window.setTimeout=(fn,ms,...args)=>{if(ms>=10000&&ms<=15001){window.nextGap=()=>fn(...args);return native(()=>{},60000)}return native(fn,ms,...args)};
  const src=Object.getOwnPropertyDescriptor(HTMLMediaElement.prototype,'src');
  Object.defineProperty(HTMLMediaElement.prototype,'src',{...src,set(value){
   if(window.delayNext){window.delayNext=false;const v=this;window.releaseSource=()=>{src.set.call(v,value);v.load()};}
   else src.set.call(this,value);
  }});
  // Freeze only after a genuine fresh presentation. This measures the switch
  // itself separately from the intentional bright particles inside the movie.
  const frame=HTMLVideoElement.prototype.requestVideoFrameCallback;
  HTMLVideoElement.prototype.requestVideoFrameCallback=function(fn){const v=this;return frame.call(v,(...args)=>{fn(...args);if(window.freezeFirstFrame){window.freezeFirstFrame=false;v.pause()}})};
 });
 check('Install',(await page.evaluate(source)).ok);
 await page.locator('input').setInputFiles(media);check('Attach',(await page.evaluate(()=>__codexDragonWallpaperV1.attach())).ok);
 await page.waitForFunction(()=>__codexDragonWallpaperV1.status().firstFrameConfirmed);
 // A normal 15-second clip has long since finished its initial 650ms reveal.
 // Let that reveal finish before seeking forward to its real final frame.
 await page.waitForTimeout(750);
 async function capture(name){const png=await page.screenshot();const at=await page.evaluate(()=>performance.now());fs.writeFileSync(path.join(out,name+'.png'),png);const frame=await sharp(png).removeAlpha().raw().toBuffer({resolveWithObject:true});return{...frame,at};}
 function diff(a,b){let sum=0,max=0;for(let i=0;i<a.length;i++){const d=Math.abs(a[i]-b[i]);sum+=d;max=Math.max(max,d)}return{mean:sum/a.length,max};}
 function mean(frame){const a=[0,0,0];let n=0;for(let y=400;y<650;y++)for(let x=20;x<180;x++){const i=(y*frame.info.width+x)*3;for(let k=0;k<3;k++)a[k]+=frame.data[i+k];n++}return a.map(v=>v/n);}
 for(const clip of ['particles','ambient']){
  await page.evaluate(()=>{const v=document.querySelector('video');v.currentTime=v.duration-.03;void v.play();});
  await page.waitForFunction(()=>__codexDragonWallpaperV1.status().betweenAppearances);
  const before=await capture(clip+'-before');
  await page.evaluate(clip=>{choice=clip==='particles'?.1:.9;window.delayNext=true;window.nextGap();},clip);
  await page.waitForFunction(()=>typeof window.releaseSource==='function');
  const waiting=await capture(clip+'-waiting');
  const delta=diff(before.data,waiting.data);
  const item={to:clip,decodeGapPixels:delta,means:[mean(before),mean(waiting)],times:[before.at,waiting.at]};report.transitions.push(item);
  check(clip+' decode gap keeps actual screen pixels',delta.mean<.6&&delta.max<=3);
  await page.evaluate(()=>{window.freezeFirstFrame=true;window.releaseSource();window.releaseSource=null;});
  for(let i=0;i<18;i++){
   await page.waitForTimeout(40);const shot=await capture(clip+'-fade-'+String(i).padStart(2,'0'));item.means.push(mean(shot));item.times.push(shot.at);
  }
  item.largestStep=Math.max(...item.means.slice(1).flatMap((m,i)=>m.map((v,k)=>Math.abs(v-item.means[i][k]))));
  // Screenshot capture itself takes time. Normalize differences by measured
  // elapsed time instead of treating 100ms screenshots as consecutive frames.
  item.maxChangePer60HzFrame=Math.max(...item.means.slice(1).flatMap((m,i)=>m.map((v,k)=>Math.abs(v-item.means[i][k])*1000/60/(item.times[i+1]-item.times[i]))));
  const first=item.means[1],last=item.means.at(-1);
  check(clip+' fade never undershoots or over-brightens endpoints',item.means.every(m=>m.every((v,k)=>v>=Math.min(first[k],last[k])-1&&v<=Math.max(first[k],last[k])+1)));
  check(clip+' fade changes smoothly over measured time',item.maxChangePer60HzFrame<2);
  const status=await page.evaluate(()=>__codexDragonWallpaperV1.status());
  check(clip+' has a confirmed new frame',status.firstFrameConfirmed);
  check(clip+' keeps only one video',await page.locator('video').count(),1);
  check(clip+' releases still pixel storage after transition',await page.locator('canvas').evaluate(c=>c.hidden&&c.width===0&&c.height===0));
 }
 // A source that is still pending when pressure arrives must release the still.
 await page.evaluate(()=>{const v=document.querySelector('video');v.currentTime=v.duration-.03;void v.play()});
 await page.waitForFunction(()=>__codexDragonWallpaperV1.status().betweenAppearances);
 await page.evaluate(()=>{choice=.1;delayNext=true;nextGap();__codexDragonWallpaperV1.memoryPressure(true)});
 check('Pressure releases held frame',await page.locator('canvas').evaluate(c=>c.hidden&&c.width===0&&c.height===0));
 check('Pressure removes shell override',(await page.evaluate(()=>__codexDragonWallpaperV1.status())).wallpaperApplied,false);
 await page.evaluate(()=>__codexDragonWallpaperV1.dispose());check('Dispose removes media nodes',await page.locator('canvas,video').count(),0);
 report.passed=true;console.log(JSON.stringify({passed:true,checks:report.checks.length,transitions:report.transitions.map(t=>({to:t.to,gap:t.decodeGapPixels,maxStep:t.largestStep}))}));
})().catch(e=>{report.error=e.stack;console.error(e.message);process.exitCode=1})
 .finally(async()=>{clearTimeout(deadline);if(browser)await browser.close();fs.writeFileSync(path.join(out,'results.json'),JSON.stringify(report,null,2))});
