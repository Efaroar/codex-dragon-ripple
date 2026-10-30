'use strict';
// Offline regression: real packaged videos in a synthetic shell, never Codex.
// Seek to real clip endings; shorten only the random 10-15 second quiet interval.
const fs = require('fs'), path = require('path'), assert = require('assert/strict'), crypto = require('crypto');
const { chromium } = require('playwright');
const [output, mediaRoot, sourcePath] = process.argv.slice(2);
if (!output || !mediaRoot || !sourcePath) throw Error('Need result.json, package directory, renderer.js');
const source = fs.readFileSync(sourcePath, 'utf8');
const manifest = JSON.parse(fs.readFileSync(path.join(mediaRoot, 'source/media-manifest.json')));
const files = ['dragon-wallpaper-ambient-2k-144fps.mp4', 'dragon-wallpaper-particles-1440p48.mp4']
  .map(name => path.join(mediaRoot, manifest.files.find(f => f.path.endsWith('/' + name)).path));
const report = { passed: false, checks: [], transitions: [], actualCodexStarted: false, realPackagedMedia: true,
  sourceSha256: crypto.createHash('sha256').update(source).digest('hex') };
const check = (label, actual, expected = true) => { assert.deepEqual(actual, expected, label); report.checks.push(label); };
let browser;
const deadline = setTimeout(() => { if (browser) void browser.close(); }, 55000);
(async () => {
  browser = await chromium.launch({ executablePath: process.env.CHROME_BIN, headless: true,
    args: ['--disable-background-networking', '--disable-component-update', '--no-first-run'] });
  const context = await browser.newContext({ viewport: { width: 1000, height: 700 } });
  await context.route('**/*', r => r.abort());
  const page = await context.newPage(); page.setDefaultTimeout(5000);
  const errors = []; page.on('pageerror', e => errors.push(e.message));
  await page.setContent(`<html><head><style>
    :root{--color-surface:#1d1e2c;--color-surface-elevated-secondary:#343646}
    html,body,#root,#outer,main{width:100%;height:100%;margin:0}
    #outer,main,#app-shell-sidebar{background:var(--color-surface)}
    #app-shell-sidebar{position:absolute;width:180px;height:100%}
    nav{height:100%} main{padding-left:190px;box-sizing:border-box} article{padding:80px 20px}
    #composer{background:var(--composer-layout-surface-background,var(--color-surface-elevated-secondary));
      backdrop-filter:var(--composer-layout-surface-backdrop-filter,none)}
    </style></head><body><div id="root"><div id="outer" data-app-shell-frame>
    <aside id="app-shell-sidebar"><nav data-app-navigation-rail>Navigation</nav></aside>
    <main class="_MainContentSurface_test_2" data-app-shell-main-surface="default">
    <div class="_WorkspaceContent_test_2"><article>Synthetic conversation
    <div id="composer" class="_ComposerLayoutRoot_test_2" data-composer-surface-variant="default"><textarea></textarea></div>
    </article></div></main></div></div></body></html>`);
  await page.evaluate(() => {
    const nativeTimeout = window.setTimeout;
    window.setTimeout = (fn, ms, ...args) => nativeTimeout(fn, ms >= 10000 && ms <= 15001 ? 80 : ms, ...args);
    window.choice = 0.9; Math.random = () => window.choice;
    window.blobs = new Set(); window.maxBlobs = 0; window.allocations = 0;
    window.trace = { removals: 0, hidden: 0, samples: [] };
    window.snapshot = () => {
      const s = document.getElementById('codex-dragon-stage-v1');
      return { marker: document.documentElement.getAttribute('data-codex-dragon-background'),
        stageHidden: s.hidden, shell: getComputedStyle(document.getElementById('outer')).backgroundColor,
        composer: getComputedStyle(document.getElementById('composer')).backgroundColor };
    };
    const create = URL.createObjectURL.bind(URL), revoke = URL.revokeObjectURL.bind(URL);
    URL.createObjectURL = f => { const u = create(f); blobs.add(u); allocations++; maxBlobs = Math.max(maxBlobs, blobs.size); return u; };
    URL.revokeObjectURL = u => { blobs.delete(u); revoke(u); };
    const load = HTMLMediaElement.prototype.load;
    HTMLMediaElement.prototype.load = function () {
      if (this.getAttribute('src') && window.monitoring) trace.samples.push(snapshot());
      const result = load.call(this);
      if (this.getAttribute('src') && window.pressureOnNextSource) {
        pressureOnNextSource = false; __codexDragonWallpaperV1.memoryPressure(true);
      }
      return result;
    };
    const remove = Element.prototype.removeAttribute;
    Element.prototype.removeAttribute = function (name) {
      if (window.monitoring && this === document.documentElement && name === 'data-codex-dragon-background') trace.removals++;
      return remove.call(this, name);
    };
    function sample() {
      if (window.monitoring) { const s = snapshot(); trace.samples.push(s); if (s.stageHidden) trace.hidden++; }
      window.sampleFrame = requestAnimationFrame(sample);
    }
    window.sampleFrame = requestAnimationFrame(sample);
  });
  check('Renderer installs', (await page.evaluate(source)).code, 'installed');
  await page.locator('#codex-dragon-file-v1').setInputFiles(files);
  check('Real media attaches', (await page.evaluate(() => __codexDragonWallpaperV1.attach())).ok);
  async function state() { return page.evaluate(() => __codexDragonWallpaperV1.status()); }
  async function visible(clip) {
    await page.waitForFunction(expected => { const s = __codexDragonWallpaperV1.status();
      return s.activeClip === expected && s.playing && s.firstFrameConfirmed && s.stageVisible && s.wallpaperApplied && !s.betweenAppearances;
    }, clip, { timeout: 8000 });
  }
  await visible('ambient');
  async function next(clip, pressure = false) {
    const before = await state();
    await page.evaluate(({ clip, pressure }) => {
      window.choice = clip === 'particles' ? 0.1 : 0.9;
      window.trace = { removals: 0, hidden: 0, samples: [] }; window.monitoring = true;
      window.pressureOnNextSource = pressure;
      const v = document.querySelector('#codex-dragon-stage-v1 video'); v.currentTime = v.duration - 0.06;
    }, { clip, pressure });
    await page.waitForFunction(cycles => __codexDragonWallpaperV1.status().completedCycles > cycles, before.completedCycles);
    if (pressure) {
      await page.waitForFunction(() => __codexDragonWallpaperV1.status().memoryPressure);
      await page.evaluate(() => window.monitoring = false);
      return;
    }
    await visible(clip);
    const trace = await page.evaluate(() => { window.monitoring = false; return window.trace; });
    report.transitions.push({ from: before.activeClip, to: clip, ...trace });
    const label = before.activeClip + ' -> ' + clip;
    check(label + ' never removes app background marker', trace.removals, 0);
    check(label + ' never hides continuous background', trace.hidden, 0);
    check(label + ' sampled during decode/play', trace.samples.length > 0);
    check(label + ' keeps shell transparent in every sample', trace.samples.every(s => s.marker === 'v1' && !s.stageHidden && s.shell === 'rgba(0, 0, 0, 0)'));
    check(label + ' keeps composer paint stable', new Set(trace.samples.map(s => s.composer)).size, 1);
    check(label + ' confirms a fresh decoded frame', (await state()).firstFrameConfirmed);
  }
  await next('ambient');
  await next('particles');
  await next('particles');
  await next('ambient');
  check('Only one video element', await page.locator('video').count(), 1);
  check('Never owns two video URLs', await page.evaluate(() => maxBlobs), 1);
  check('Same clips do not reload', await page.evaluate(() => allocations), 3);
  // Pressure arriving while a replacement decoder is starting must still hide
  // the retained surface, release its URL, and recover without a stale frame.
  await next('particles', true);
  let s = await state();
  check('Pressure during switch hibernates', [s.dormant, s.prepared, s.wallpaperApplied, s.firstFrameConfirmed], [true, false, false, false]);
  check('Pressure releases replacement source', await page.evaluate(() => blobs.size), 0);
  await page.evaluate(() => { __codexDragonWallpaperV1.pause(); __codexDragonWallpaperV1.memoryPressure(false); });
  check('Manual pause prevents wake', (await state()).dormant);
  await page.evaluate(() => __codexDragonWallpaperV1.reveal()); await visible('particles');
  await page.locator('textarea').fill('Input remains usable');
  check('Input remains usable', await page.locator('textarea').inputValue(), 'Input remains usable');
  // A real decoder error in the optional clip takes the existing bounded path
  // back to ambient, retaining the same continuous shell backgrounds.
  await page.evaluate(() => {
    window.trace = { removals: 0, hidden: 0, samples: [] }; window.monitoring = true;
    const v = document.querySelector('video'); v.src = 'data:video/mp4;base64,bm90LWEtdmlkZW8='; v.load();
  });
  await visible('ambient');
  const fallback = await page.evaluate(() => { window.monitoring = false; return trace; });
  check('Optional clip error falls back', (await state()).alternateFailed);
  check('Fallback keeps wallpaper marker', fallback.removals, 0);
  check('Fallback keeps continuous background', fallback.samples.every(x => !x.stageHidden && x.marker === 'v1'));
  await page.evaluate(() => { cancelAnimationFrame(sampleFrame); __codexDragonWallpaperV1.dispose(); });
  check('All sources released on disposal', await page.evaluate(() => blobs.size), 0);
  check('Owned UI removed on disposal', await page.locator('#codex-dragon-stage-v1,#codex-dragon-file-v1,#codex-dragon-style-v1').count(), 0);
  check('Native backgrounds restored on disposal', await page.locator('#outer').evaluate(n => getComputedStyle(n).backgroundColor), 'rgb(29, 30, 44)');
  check('No page errors', errors, []);
  report.passed = true; console.log(JSON.stringify({ passed: true, checks: report.checks.length }));
})().catch(e => { report.error = e.stack; console.error(e.message); process.exitCode = 1; })
  .finally(async () => { clearTimeout(deadline); if (browser) await browser.close(); fs.writeFileSync(output, JSON.stringify(report, null, 2)); });
