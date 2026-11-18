import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
import {installRankFixtures,visualRanks} from './rank-seasons.rank-fixtures.mjs';
const repo=fileURLToPath(new URL('../../..',import.meta.url));
const require=createRequire(path.join(repo,'.local-database/rank-seasons-phase10/tools/package.json'));
const {chromium}=require('playwright'),{default:AxeBuilder}=require('@axe-core/playwright');
const before=process.argv.includes('--before'),origin='http://localhost:5182';
const releaseRun=process.env.SPORTHUB_RELEASE_QA_RUN;
assert.ok(!releaseRun || /^[a-zA-Z0-9_-]+$/.test(releaseRun),'QA run must be a single directory name');
const folder=releaseRun?path.join(repo,'.local-database/rank-seasons-phase14',releaseRun,'ranks'):path.join(repo,'.local-database/rank-seasons-phase10-3',before?'before':'after');
await mkdir(folder,{recursive:true});
const browser=await chromium.launch({channel:'msedge',headless:true});
const results=[];let flows=[];
async function rankMetrics(page) {
  return page.evaluate(()=>{
    const canvas=document.createElement('canvas');canvas.width=canvas.height=1;
    const ctx=canvas.getContext('2d',{willReadFrequently:true});
    function color(value){ctx.clearRect(0,0,1,1);ctx.fillStyle=value;ctx.fillRect(0,0,1,1);return [...ctx.getImageData(0,0,1,1).data].slice(0,3);}
    function background(element){const chain=[];for(let e=element;e;e=e.parentElement)chain.unshift(e);ctx.clearRect(0,0,1,1);ctx.fillStyle='#fff';ctx.fillRect(0,0,1,1);for(const e of chain){ctx.fillStyle=getComputedStyle(e).backgroundColor;ctx.fillRect(0,0,1,1);}return [...ctx.getImageData(0,0,1,1).data].slice(0,3);}
    function luminance(rgb){const c=rgb.map(x=>{x/=255;return x<=0.04045?x/12.92:((x+0.055)/1.055)**2.4;});return c[0]*.2126+c[1]*.7152+c[2]*.0722;}
    return [...document.querySelectorAll('.rank-tier,.elo-value')].map(e=>{const style=getComputedStyle(e),a=luminance(color(style.color)),b=luminance(background(e));return {kind:e.classList.contains('rank-tier')?'badge':'elo',tier:e.dataset.rankTier,label:e.textContent.trim(),contrast:(Math.max(a,b)+.05)/(Math.min(a,b)+.05),height:e.getBoundingClientRect().height,fontVariant:style.fontVariantNumeric,transition:style.transitionDuration,animation:style.animationName};});
  });
}
try {
  for(const theme of before?['light']:['light','dark'])for(const viewport of before?[{width:1440,height:900},{width:390,height:844}]:[{width:1440,height:900},{width:768,height:1024},{width:390,height:844},{width:320,height:700}])for(const [name,route] of [['leaderboard','/leaderboard'],['profile','/profile'],['admin','/admin/rank-seasons']]) {
    const context=await browser.newContext({viewport,locale:'vi-VN',timezoneId:'Asia/Bangkok',colorScheme:theme});
    await context.addInitScript(theme=>localStorage.setItem('theme',theme),theme);
    await context.route('**/*',r=>new URL(r.request().url()).origin===origin?r.continue():r.abort());
    const page=await context.newPage();const errors=[];page.on('pageerror',e=>errors.push(e.message));
    if(!before)await installRankFixtures(page,origin);
    await page.goto(origin+route,{waitUntil:'networkidle'});assert.equal(new URL(page.url()).origin,origin);
    const id=`${name}-${theme}-${viewport.width}`;
    await page.screenshot({path:path.join(folder,id+'.png'),fullPage:true});
    const overflow=await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth);
    const axe=before?null:await new AxeBuilder({page}).withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze();
    const metrics=before?[]:await rankMetrics(page);
    const rowHeights=before?[]:await page.locator('tbody tr').evaluateAll(rows=>rows.map(e=>e.getBoundingClientRect().height));
    results.push({id,overflow,errors,metrics,rowHeights,violations:axe?.violations.map(v=>({id:v.id,nodes:v.nodes.map(n=>n.target)}))});
    if(!before){assert.equal(overflow,false,id);assert.deepEqual(errors,[],id);assert.deepEqual(axe.violations,[],id);}
    if(!before && name!=='admin') {
      for(const [tier] of visualRanks)assert.equal(await page.locator(`[data-rank-tier="${tier}"]`).count(),1,id+' '+tier);
      for(const metric of metrics){assert.ok(metric.contrast>=4.5,`${id}: ${metric.label} contrast ${metric.contrast}`);assert.equal(metric.animation,'none');if(metric.kind==='elo')assert.ok(metric.fontVariant.includes('tabular-nums'));}
      assert.ok(rowHeights.every(h=>h<=52),id+' row heights');
      const region=page.getByRole('region',{name:'Bảng xếp hạng, có thể cuộn ngang',exact:true}).first();
      await region.evaluate(e=>{const cell=e.querySelectorAll('th')[3];e.scrollLeft+=cell.getBoundingClientRect().left-e.getBoundingClientRect().left-100;});
      await region.screenshot({path:path.join(folder,`palette-${name}-${theme}-${viewport.width}.png`)});
    }
    await context.close();
  }
  if(!before) {
    for(const theme of ['light','dark']) {
      const context=await browser.newContext({viewport:{width:390,height:844},locale:'vi-VN',timezoneId:'Asia/Bangkok',colorScheme:theme,reducedMotion:'reduce'});
      await context.addInitScript(theme=>localStorage.setItem('theme',theme),theme);
      await context.route('**/*',r=>new URL(r.request().url()).origin===origin?r.continue():r.abort());
      const page=await context.newPage();await installRankFixtures(page,origin);
      await page.goto(origin+'/leaderboard',{waitUntil:'networkidle'});
      const values=await page.locator('.elo-value').evaluateAll(rows=>rows.map(e=>e.lastChild.textContent));assert.deepEqual(values,[...visualRanks.map(([,value])=>String(value)),'37']);
      const metrics=await rankMetrics(page);assert.ok(metrics.every(x=>x.transition.split(',').every(v=>v.trim()==='0s')&&x.animation==='none'));
      const region=page.getByRole('region',{name:'Bảng xếp hạng, có thể cuộn ngang',exact:true});await region.focus();const beforeScroll=await region.evaluate(e=>e.scrollLeft);for(let n=0;n<5;n++)await page.keyboard.press('ArrowRight');await page.waitForTimeout(150);assert.ok(await region.evaluate(e=>e.scrollLeft)>beforeScroll);
      assert.equal(await page.locator('.rank-tier[tabindex]').count(),0);assert.equal(await page.locator('.rank-tier svg:not([aria-hidden="true"])').count(),0);
      const currentColor=await page.locator('[data-rank-tier="CHALLENGER"]').evaluate(e=>getComputedStyle(e).color);
      await page.getByRole('button',{name:theme==='light'?'Chế độ tối':'Chế độ sáng',exact:true}).click();
      await page.waitForFunction(([color])=>getComputedStyle(document.querySelector('[data-rank-tier="CHALLENGER"]')).color!==color,[currentColor]);
      assert.deepEqual(await page.locator('.elo-value').evaluateAll(rows=>rows.map(e=>e.lastChild.textContent)),values);
      assert.ok((await rankMetrics(page)).every(x=>x.contrast>=4.5));
      await region.screenshot({path:path.join(folder,`reduced-motion-${theme}.png`)});
      flows.push({name:`reduced-motion-keyboard-theme-switch-${theme}`,passed:true,metrics});await context.close();
    }
  }
}finally{await writeFile(path.join(folder,'results.json'),JSON.stringify({capturedAtUtc:new Date().toISOString(),browser:browser.version(),results,flows},null,2));await browser.close();}
console.log(JSON.stringify({folder,captures:results.length}));
