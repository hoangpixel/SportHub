import assert from 'node:assert/strict';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import {fileURLToPath} from 'node:url';
const repo=fileURLToPath(new URL('../../..',import.meta.url));const require=createRequire(path.join(repo,'.local-database/rank-seasons-phase10/tools/package.json'));
const {chromium}=require('playwright'),{default:AxeBuilder}=require('@axe-core/playwright');
const releaseRun=process.env.SPORTHUB_RELEASE_QA_RUN;
assert.ok(!releaseRun || /^[a-zA-Z0-9_-]+$/.test(releaseRun),'QA run must be a single directory name');
const folder=releaseRun?path.join(repo,'.local-database/rank-seasons-phase14',releaseRun,'preview'):path.join(repo,'.local-database/rank-seasons-phase12/browser');await mkdir(folder,{recursive:true});
const origin='http://localhost:5184',browser=await chromium.launch({channel:'msedge',headless:true});const results=[];
try{
for(const theme of ['light','dark'])for(const width of [390,1440]){
const context=await browser.newContext({viewport:{width,height:900},locale:'vi-VN',timezoneId:'Asia/Bangkok',colorScheme:theme});await context.addInitScript(t=>localStorage.setItem('theme',t),theme);
await context.route('**/*',r=>new URL(r.request().url()).origin===origin?r.continue():r.abort());const page=await context.newPage();let mode='valid',version=3;const calls=[];
page.on('request',r=>{if(r.url().includes('/__fixture/api'))calls.push({method:r.method(),url:r.url()});});
await page.route('**/finalize-preview?*',async r=>{
const q=new URL(r.request().url()).searchParams,p=Number(q.get('page')||1);
if(mode==='error'||mode==='denied'){await r.fulfill({status:mode==='denied'?403:500,json:{message:'fixture error'}});return;}
const terminal=['CLOSED','VOIDED'].includes(mode),blocked=['empty','pending','missing'].includes(mode);
await r.fulfill({json:{seasonId:8,sportId:5,name:'Mùa thử xem trước',status:terminal?mode:'CLOSING',version,playerCount:45,completedMatchCount:10,pendingMatchCount:mode==='pending'?1:0,candidateGatePassed:!terminal&&!blocked,blockers:mode==='empty'?['EMPTY_SEASON_REQUIRES_VOID']:mode==='pending'?['PENDING_MATCH']:mode==='missing'?['MISSING_ACTIVATION_PROOF','ENROLLMENT_UNVERIFIED']:[],expectedSnapshotCount:terminal||blocked?null:45,totalEloBefore:20000,totalEloAfter:10000,capturedAtUtc:new Date().toISOString(),policyId:'RANK_SEASON_FINALIZATION_V1',evidenceFingerprint:String(version).repeat(64),total:45,page:p,size:20,items:Array.from({length:p===3?5:20},(_,i)=>({userId:(p-1)*20+i+1,finalPosition:(p-1)*20+i+1,finalRating:609-i,finalTier:'GOLD',nextSeasonInitialRating:304-i,rankedMatches:1,wins:1,losses:0,draws:0}))}});
});
await page.goto(origin+'/admin/rank-seasons/8',{waitUntil:'networkidle'});
const panel=page.locator('[data-slot="card"]').filter({has:page.getByRole('heading',{name:'Xem trước kết quả chốt mùa',exact:true})});
await panel.getByText('Người chơi #1',{exact:true}).waitFor();await panel.getByRole('button',{name:'Sau',exact:true}).click();await panel.getByText('Người chơi #21',{exact:true}).waitFor();
version=4;await panel.getByRole('button',{name:'Tải lại bản xem trước'}).click();await panel.getByText('Phiên bản dữ liệu: Bản số 4',{exact:true}).waitFor();await panel.getByText('Người chơi #1',{exact:true}).waitFor();
await panel.locator('summary').focus();await page.keyboard.press('Enter');assert.equal(await panel.locator('details').getAttribute('open'),'');
for(const state of ['valid','empty','pending','missing','CLOSED','VOIDED','error','denied']){
mode=state;if(['error','denied'].includes(state)){await panel.getByRole('button',{name:'Tải lại bản xem trước'}).click();await panel.getByRole('alert').waitFor();}
else {await panel.getByRole('button',{name:'Tải lại bản xem trước'}).click();await page.waitForLoadState('networkidle');await panel.getByText('Phiên bản dữ liệu: Bản số 4',{exact:true}).waitFor();}
const axe=await new AxeBuilder({page}).include('main').withTags(['wcag2a','wcag2aa','wcag21aa']).analyze();assert.deepEqual(axe.violations,[],state);
assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
await page.screenshot({path:path.join(folder,`${theme}-${width}-${state}.png`),fullPage:true});results.push({theme,width,state,violations:axe.violations.length});
if(state==='error'){mode='valid';await panel.getByRole('button',{name:'Thử lại',exact:true}).click();await panel.getByText('Người chơi #1',{exact:true}).waitFor();}
}
assert.ok(calls.every(r=>r.method==='GET'));await context.close();
}
}finally{await writeFile(path.join(folder,'results.json'),JSON.stringify({browser:browser.version(),results},null,2));await browser.close();}
