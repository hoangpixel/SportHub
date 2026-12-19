// Real application only. Credentials arrive via stdin, never files/argv/output.
import assert from 'node:assert/strict';
import { createRequire } from 'node:module';
import { fileURLToPath } from 'node:url';
import { writeFile } from 'node:fs/promises';
import path from 'node:path';
let input='';for await(const chunk of process.stdin)input+=chunk;
const config=JSON.parse(input);input='';
const repo=fileURLToPath(new URL('../../..',import.meta.url));
assert.ok(config.folder.startsWith(path.join(repo,'.local-database','rank-seasons-phase11')+path.sep));
const require=createRequire(path.join(repo,'.local-database/rank-seasons-phase10/tools/package.json'));
const {chromium}=require('playwright');
const browser=await chromium.launch({channel:'msedge',headless:true});
const evidence={realApi:config.apiBase||'http://localhost:5190/api',frontend:'http://localhost:5191',requests:[],preview:[],captures:[],checks:[],failures:[]};
const pending=[];
try {
  if(config.phase15){const {runControlledFinalization}=await import('./rank-seasons.phase15.browser.mjs');await runControlledFinalization({browser,config,evidence});}
  if(config.negative){const {runRealNegativeFlows}=await import('./rank-seasons.real-negative-flows.mjs');await runRealNegativeFlows({browser,config,evidence});}
  for(const theme of config.negative||config.phase15?[]:config.restartOnly?['dark']:['light','dark'])for(const width of config.restartOnly?[390]:[1440,390]) {
    const context=await browser.newContext({viewport:{width,height:width===1440?900:844},locale:'vi-VN',colorScheme:theme});
    await context.addInitScript(theme=>localStorage.setItem('theme',theme),theme);
    // Network containment only: allowed local requests are never fulfilled/mocked.
    await context.route('**/*',r=>['http://localhost:5190','http://localhost:5191',new URL(evidence.realApi).origin].includes(new URL(r.request().url()).origin)?r.continue():r.abort());
    const page=await context.newPage();page.setDefaultTimeout(15000);
    page.on('response',r=>{if(r.url().startsWith(evidence.realApi)){
      const u=new URL(r.url());evidence.requests.push({method:r.request().method(),path:u.pathname,status:r.status()});
      if(u.pathname.endsWith('/finalize-preview')&&r.status()===200)pending.push(r.json().then(p=>evidence.preview.push({candidateGatePassed:p.candidateGatePassed,productionFinalizeEnabled:p.productionFinalizeEnabled,version:p.version,players:p.playerCount,items:p.items?.length})).catch(()=>{}));
    }});
    const shot=async name=>{const file=`real-${config.stage}-${theme}-${width}-${name}.png`;await page.screenshot({path:path.join(config.folder,file),fullPage:true});evidence.captures.push(file);};
    await page.goto('http://localhost:5191/login',{waitUntil:'networkidle'});
    const form=page.locator('.auth-sign-in form');await form.getByLabel('Tên đăng nhập hoặc email',{exact:true}).fill(config.username);await form.getByLabel('Mật khẩu',{exact:true}).fill(config.password);
    await form.getByRole('button',{name:'Đăng nhập',exact:true}).click();
    await page.waitForURL(url=>url.pathname!='/login');evidence.checks.push(`${theme}/${width}: real form login`);
    await page.goto('http://localhost:5191/leaderboard',{waitUntil:'networkidle'});
    await page.getByRole('combobox',{name:/^Môn thể thao/}).click();
    const sportInput=page.getByRole('combobox',{name:'Tìm môn thể thao',exact:true});await sportInput.fill(config.sportName);
    await page.getByRole('option',{name:config.sportName,exact:true}).click();
    await page.getByRole('navigation',{name:'Phân trang bảng xếp hạng',exact:true}).getByText('24 người chơi',{exact:false}).waitFor();
    await page.getByRole('combobox',{name:/Chọn mùa giải/}).click();await page.getByRole('combobox',{name:'Tìm mùa theo tên hoặc số mùa',exact:true}).fill('1');
    await page.getByRole('option').filter({has:page.getByText(config.seasonName,{exact:true})}).click();
    const pager=page.getByRole('navigation',{name:'Phân trang bảng xếp hạng',exact:true});await pager.getByRole('button',{name:'Sau',exact:true}).click();await pager.getByText('Trang 2 / 2',{exact:false}).waitFor();await pager.getByRole('button',{name:'Trước',exact:true}).click();
    await pager.getByText('Trang 1 / 2',{exact:false}).waitFor();await shot('leaderboard');await page.reload({waitUntil:'networkidle'});await page.getByRole('heading',{name:'Bảng xếp hạng theo mùa'}).waitFor();
    for(const [route,name]of [['/profile','profile'],['/admin/rank-seasons','admin'],[`/admin/rank-seasons/${config.seasonId}`,'detail'],['/admin/rank-seasons/readiness','readiness'],['/admin/rank-seasons/scheduler','scheduler']]){
      await page.goto('http://localhost:5191'+route,{waitUntil:'networkidle'});assert.equal(new URL(page.url()).pathname,route);await shot(name);
      if(name==='detail'){
        await page.getByText('Chức năng chốt mùa chưa được kích hoạt trên hệ thống này.',{exact:true}).waitFor();
        if(config.restartOnly)await page.getByText('Đang đối soát',{exact:true}).first().waitFor();
      }
    }
    evidence.checks.push(`${theme}/${width}: sport/season search, real player pagination, profile/admin/preview/readiness/scheduler/reload`);
    await context.close();
  }
  assert.ok(evidence.requests.some(r=>r.path==='/api/auth/login'&&r.status===200));
  assert.ok(evidence.requests.some(r=>r.path.endsWith('/finalize-preview')&&r.status===200));
  assert.ok(evidence.requests.every(r=>r.status<500));
} catch(error) {evidence.failures.push({message:error.message.replaceAll(config.password,'[redacted]')});process.exitCode=1;}
finally {await Promise.allSettled(pending);try{await browser.close();}finally{await writeFile(path.join(config.folder,`real-browser-results-${config.stage}.json`),JSON.stringify(evidence,null,2));}}
