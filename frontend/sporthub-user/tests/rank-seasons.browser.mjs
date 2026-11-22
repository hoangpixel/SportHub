// Isolated real-browser QA, separate from SSR/component tests. Run the visual fixture server first.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { mkdir, writeFile } from 'node:fs/promises';
import { fileURLToPath } from 'node:url';
import path from 'node:path';
import { runBrowserFlows } from './rank-seasons.browser-flows.mjs';
const repo = fileURLToPath(new URL('../../..', import.meta.url));
const qaRequire = createRequire(path.join(process.env.SPORTHUB_QA_TOOLS || path.join(repo,'.local-database/rank-seasons-phase10/tools'),'package.json'));
const { chromium } = qaRequire('playwright');
const { default:AxeBuilder } = qaRequire('@axe-core/playwright');
const origin = process.env.SPORTHUB_QA_ORIGIN || 'http://localhost:5179';
assert.ok(['http://localhost:5179','http://localhost:5182'].includes(origin),'Loopback fixture origins only');
const folder = path.join(repo,'.local-database/rank-seasons-phase10',process.env.SPORTHUB_QA_RUN || new Date().toISOString().replaceAll(/[:.]/g,'-'));
await mkdir(folder,{recursive:true});
const browser = await chromium.launch({channel:'msedge',headless:true});
const evidence = {capturedAtUtc:new Date().toISOString(),origin,browser:'Microsoft Edge (owned ephemeral headless context)',version:browser.version(),playwright:qaRequire('playwright/package.json').version,viewports:[],flows:[],failures:[]};
const viewports = [{width:1440,height:900},{width:768,height:1024},{width:390,height:844},{width:320,height:700}];
const routes = ['/admin/rank-seasons','/admin/rank-seasons/8','/admin/rank-seasons/readiness','/admin/rank-seasons/scheduler','/leaderboard','/profile'];
async function context(viewport,theme='light') {
  const context=await browser.newContext({viewport,locale:'vi-VN',timezoneId:'Asia/Bangkok',colorScheme:theme});
  await context.addInitScript(theme=>{localStorage.setItem('theme',theme);},theme);
  await context.route('**/*',route=>{
    const url=new URL(route.request().url());
    if(url.origin===origin || ['data:','blob:'].includes(url.protocol))return route.continue();
    return route.abort('blockedbyclient');
  });
  return context;
}
function verifyOrigin(page) { assert.equal(new URL(page.url()).origin,origin,'Refuse interaction outside the verified fixture origin'); }
async function navigate(page,route) {
  await page.goto(origin+route,{waitUntil:'networkidle'});verifyOrigin(page);
  await page.locator('body').waitFor();
  await page.waitForFunction(()=>!document.body.innerText.includes('Đang tải dữ liệu mùa…'),{timeout:15000});
}
async function capture(page,name,metadata={}) {
  verifyOrigin(page);
  const filename=name+'.png';await page.screenshot({path:path.join(folder,filename),fullPage:!metadata.viewportOnly});
  return {file:filename,url:page.url(),viewport:page.viewportSize(),...metadata};
}
async function layout(page) {
  return page.evaluate(()=>({viewport:innerWidth,documentWidth:document.documentElement.scrollWidth,unexpectedDesktopTableOverflow:innerWidth>=1280 && [...document.querySelectorAll('.overflow-x-auto')].some(e=>e.scrollWidth>e.clientWidth+1),offscreenControls:[...document.querySelectorAll('button,input,select,textarea')].filter(e=>{
    const r=e.getBoundingClientRect(),s=getComputedStyle(e);if(!r.width||!r.height||s.visibility==='hidden'||e.closest('[inert]'))return false;
    return r.left < -1 || r.right > innerWidth+1;
  }).map(e=>({tag:e.tagName,label:e.getAttribute('aria-label')||e.textContent?.trim().slice(0,60),x:e.getBoundingClientRect().x,width:e.getBoundingClientRect().width}))}));
}
async function scan(page) {
  const result=await new AxeBuilder({page}).withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze();
  return result.violations.map(v=>({id:v.id,impact:v.impact,description:v.description,help:v.help,nodes:v.nodes.map(n=>({target:n.target,summary:n.failureSummary}))}));
}
try {
  for(const viewport of (process.env.SPORTHUB_QA_FLOWS_ONLY?[]:process.env.SPORTHUB_QA_PRODUCTION_SMOKE?[viewports[0]]:viewports))for(const theme of process.env.SPORTHUB_QA_PRODUCTION_SMOKE?['light']:['light','dark']) {
    const ctx=await context(viewport,theme);const page=await ctx.newPage();
    for(const route of routes) {
      const errors=[];const onError=e=>errors.push(e.message);page.on('pageerror',onError);
      try {
        await navigate(page,route);
        const dimensions=await layout(page);
        const violations=(viewport.width===1440 || viewport.width===320)?await scan(page):[];
        const shot=await capture(page,`${viewport.width}-${theme}-${route.replaceAll('/','_')}`,{route,theme,layout:dimensions,violations,pageErrors:errors});
        evidence.viewports.push(shot);
        if(dimensions.documentWidth>viewport.width+1 || dimensions.unexpectedDesktopTableOverflow || dimensions.offscreenControls.length || errors.length || violations.length)evidence.failures.push({route,viewport,theme,layout:dimensions,violations,pageErrors:errors});
      } catch(error) { evidence.failures.push({route,viewport,theme,error:error.message}); }
      page.off('pageerror',onError);
    }
    await ctx.close();
  }
  if(!process.env.SPORTHUB_QA_MATRIX_ONLY)await runBrowserFlows({browser,context,navigate,capture,layout,scan,evidence,origin});
} finally {
  await browser.close();await writeFile(path.join(folder,'browser-results.json'),JSON.stringify(evidence,null,2));
}
console.log(JSON.stringify({folder,screenshots:evidence.viewports.length,failures:evidence.failures.length,version:evidence.version}));
if(evidence.failures.length)process.exitCode=1;
