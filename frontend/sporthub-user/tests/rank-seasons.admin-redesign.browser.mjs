import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import {fileURLToPath} from 'node:url';
import path from 'node:path';
const repo=fileURLToPath(new URL('../../..',import.meta.url)),require=createRequire(path.join(repo,'.local-database/rank-seasons-phase10/tools/package.json'));
const {chromium}=require('playwright'),{default:AxeBuilder}=require('@axe-core/playwright');
const before=process.argv.includes('--before'),folder=path.join(repo,'.local-database/rank-seasons-phase14-1',before?'before':'after');await mkdir(folder,{recursive:true});
const browser=await chromium.launch({channel:'msedge',headless:true}),results=[];
try{for(const theme of ['light','dark'])for(const [width,height] of [[1440,900],[768,1024],[390,844],[320,700]]){
const ctx=await browser.newContext({viewport:{width,height},colorScheme:theme,reducedMotion:'reduce',locale:'vi-VN',timezoneId:'Asia/Bangkok'});await ctx.addInitScript(t=>localStorage.setItem('theme',t),theme);
await ctx.route('**/*',r=>new URL(r.request().url()).origin==='http://localhost:5179'?r.continue():r.abort());
const page=await ctx.newPage();for(const [name,route] of [['list',''],['detail','/8'],['readiness','/readiness'],['scheduler','/scheduler']]){
await page.goto('http://localhost:5179/admin/rank-seasons'+route,{waitUntil:'networkidle'});
const metrics=name==='list'?await page.locator('nav[aria-label="Công cụ quản lý mùa giải"] a').evaluateAll(links=>links.map(e=>{const s=getComputedStyle(e),b=e.getBoundingClientRect(),icon=e.querySelector("svg").getBoundingClientRect(),range=document.createRange();range.selectNodeContents(e.lastChild);const text=range.getBoundingClientRect();return {iconInset:icon.left-b.left,textEndInset:b.right-text.right,verticalCenterDelta:Math.abs((icon.top+icon.height/2)-(text.top+text.height/2)),left:s.paddingLeft,right:s.paddingRight,gap:s.columnGap,height:b.height,width:b.width,radius:s.borderRadius,border:s.borderWidth,align:s.alignItems,shrink:s.flexShrink};})):[];
const violations=before?[]:(await new AxeBuilder({page}).include('main').withTags(['wcag2a','wcag2aa','wcag21aa']).analyze()).violations.map(v=>v.id);
const overflow=await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth);
if(!before){assert.equal(overflow,false,`${name}-${theme}-${width}`);assert.deepEqual(violations,[]);if(metrics.length){assert.equal(metrics.length,2);assert.equal(metrics[0].left,metrics[0].right);assert.deepEqual(metrics.map(m=>[m.left,m.right,m.gap,m.height,m.radius,m.border,m.align,m.shrink])[0],metrics.map(m=>[m.left,m.right,m.gap,m.height,m.radius,m.border,m.align,m.shrink])[1]);}}
await page.screenshot({path:path.join(folder,`${name}-${theme}-${width}.png`),fullPage:true});results.push({name,theme,width,metrics,violations,overflow});
}await ctx.close();}}finally{await writeFile(path.join(folder,'results.json'),JSON.stringify(results,null,2));await browser.close();}
