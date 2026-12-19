import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { mkdir, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
const repo=fileURLToPath(new URL('../../..',import.meta.url));
const require=createRequire(path.join(repo,'.local-database/rank-seasons-phase10/tools/package.json'));
const {chromium}=require('playwright');
const {default:AxeBuilder}=require('@axe-core/playwright');
const before=process.argv.includes('--before');
const origin='http://localhost:5182';
const run=process.env.SPORTHUB_POLISH_RUN;
assert.ok(!run || /^[a-zA-Z0-9_-]+$/.test(run),'QA run must be a single local directory name');
const folder=path.join(repo,'.local-database/rank-seasons-phase10-2',run || (before?'before':'after'));
await mkdir(folder,{recursive:true});
const browser=await chromium.launch({channel:'msedge',headless:true});
const results=[];let flows=[];
try {
  for(const theme of process.env.SPORTHUB_POLISH_FLOWS_ONLY?[]:before?['light']:['light','dark'])for(const viewport of before?[{width:1440,height:900},{width:390,height:844}]:[{width:1440,height:900},{width:768,height:1024},{width:390,height:844},{width:320,height:700}])for(const [name,route] of [['admin','/admin/rank-seasons'],['leaderboard','/leaderboard']]) {
    const context=await browser.newContext({viewport,locale:'vi-VN',timezoneId:'Asia/Bangkok',colorScheme:theme});
    await context.addInitScript(theme=>localStorage.setItem('theme',theme),theme);
    await context.route('**/*',r=>new URL(r.request().url()).origin===origin?r.continue():r.abort());
    const page=await context.newPage();const errors=[];page.on('pageerror',e=>errors.push(e.message));
    await page.goto(origin+route,{waitUntil:'networkidle'});assert.equal(new URL(page.url()).origin,origin);
    const id=`${name}-${theme}-${viewport.width}`;
    await page.screenshot({path:path.join(folder,id+'.png'),fullPage:true});
    const overflow=await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth);
    const axe=before?null:await new AxeBuilder({page}).withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze();
    results.push({id,overflow,errors,violations:axe?.violations.map(v=>({id:v.id,nodes:v.nodes.map(n=>n.target)}))});
    if(!before){assert.equal(overflow,false,id);assert.deepEqual(errors,[],id);assert.deepEqual(axe.violations,[],id);}
    if(!before && name==='leaderboard'){
      await page.getByRole('combobox',{name:/Chọn mùa giải/}).click();await page.getByRole('listbox',{name:'Kết quả tìm mùa giải'}).getByRole('option').first().waitFor();
      await page.screenshot({path:path.join(folder,`picker-${theme}-${viewport.width}.png`),fullPage:true});
      const popupScan=await new AxeBuilder({page}).withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze();
      const popupOverflow=await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth);
      results.push({id:`picker-${theme}-${viewport.width}`,overflow:popupOverflow,errors:[...errors],violations:popupScan.violations.map(v=>({id:v.id,nodes:v.nodes.map(n=>n.target)}))});
      assert.equal(popupOverflow,false);assert.deepEqual(errors,[]);assert.deepEqual(popupScan.violations,[]);
    }
    await context.close();
  }
  if(!before && !process.env.SPORTHUB_POLISH_MATRIX_ONLY){
    const {polishFlows}=await import('./rank-seasons.polish-flows.mjs');
    flows=await polishFlows({browser,origin,folder,AxeBuilder});
  }
}catch(e){flows=e.polishResults||flows;throw e;}
finally {await writeFile(path.join(folder,process.env.SPORTHUB_POLISH_FLOWS_ONLY?'flows.json':'results.json'),JSON.stringify({capturedAtUtc:new Date().toISOString(),version:browser.version(),origin,results,flows},null,2));await browser.close();}
console.log(JSON.stringify({folder,captures:results.length,flows:flows.length}));
