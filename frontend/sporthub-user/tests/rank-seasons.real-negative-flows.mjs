import assert from 'node:assert/strict';
import {readFile,writeFile,rename} from 'node:fs/promises';
import path from 'node:path';
import {createRequire} from 'node:module';

// Extends the existing real application runner; no fulfilled/mock HTTP responses.
export async function runRealNegativeFlows({browser,config,evidence}) {
  const require=createRequire(path.join(process.cwd(),'../../.local-database/rank-seasons-phase10/tools/package.json'));
  const {default:AxeBuilder}=require('@axe-core/playwright');
  const origin='http://localhost:5191',api='http://localhost:5190/api';
  const ctx=await browser.newContext({viewport:{width:1440,height:900},locale:'vi-VN',colorScheme:'light'});
  await ctx.route('**/*',async r=>{
    try{if([origin,'http://localhost:5190'].includes(new URL(r.request().url()).origin))await r.continue();else await r.abort();}
    catch(error){if(!/Route is already handled|Target.*closed|Request.*cancel/i.test(error.message))throw error;evidence.routeCancellations=(evidence.routeCancellations||0)+1;}
  });
  const page=await ctx.newPage();page.setDefaultTimeout(15000);page.setDefaultNavigationTimeout(60000);
  page.on('response',r=>{if(r.url().startsWith(api))evidence.requests.push({method:r.request().method(),path:new URL(r.url()).pathname,status:r.status()});});
  const shot=async name=>{const file=`negative-${name}.png`;await page.screenshot({path:path.join(config.folder,file),fullPage:true});evidence.captures.push(file);};
  const check=name=>evidence.checks.push(name);
  async function command(action){
    const nonce=crypto.randomUUID(),file=path.join(config.folder,'db-action-request.json');
    await writeFile(file+'.tmp',JSON.stringify({nonce,action}));
    // The Windows verifier can briefly hold the old request open while polling.
    // Preserve atomic handoff and retry only the transient sharing violation.
    for(let attempt=0;;attempt++){
      try{await rename(file+'.tmp',file);break;}
      catch(error){if(!['EPERM','EACCES','EBUSY'].includes(error.code)||attempt>=99)throw error;await new Promise(resolve=>setTimeout(resolve,50));}
    }
    const deadline=Date.now()+70000;
    while(Date.now()<deadline){try{const result=JSON.parse(await readFile(path.join(config.folder,'db-action-response.json'),'utf8'));if(result.nonce===nonce)return result.response;}catch{}await new Promise(r=>setTimeout(r,100));}
    throw new Error('Owned DB action timed out: '+action);
  }
  async function login(){
    await page.goto(origin+'/login',{waitUntil:'networkidle'});const form=page.locator('.auth-sign-in form');
    await form.getByLabel('Tên đăng nhập hoặc email',{exact:true}).fill(config.username);await form.getByLabel('Mật khẩu',{exact:true}).fill(config.password);await form.getByRole('button',{name:'Đăng nhập',exact:true}).click();await page.waitForURL(u=>u.pathname!='/login');
  }
  async function alertCheck(){
    const alert=page.getByRole('alert').first();await alert.waitFor();assert.ok((await alert.innerText()).trim().length>10);
    const result=await new AxeBuilder({page}).include('[role="alert"]').withTags(['wcag2a','wcag2aa','wcag21a','wcag21aa']).analyze();assert.deepEqual(result.violations,[]);
  }
  try {
    await page.goto(origin+'/leaderboard',{waitUntil:'networkidle'});
    const anonymous=await page.evaluate(async url=>(await fetch(url)).status,api+'/rank-seasons');assert.equal(anonymous,401);
    await page.goto(origin+'/admin/rank-seasons',{waitUntil:'networkidle'});await page.waitForURL(u=>u.pathname==='/login');await shot('anonymous-401');check('Anonymous real API 401 and protected UI redirects to login');
    await login();await page.evaluate(()=>localStorage.setItem('accessToken','invalid.jwt'));
    await page.goto(origin+'/admin/rank-seasons',{waitUntil:'networkidle'});await page.waitForURL(u=>u.pathname==='/login');assert.ok(evidence.requests.some(x=>x.status===401));await shot('invalid-token-401');check('Invalid-token real 401 clears session and UI');
    await login();await page.goto(origin+'/admin/rank-seasons/2147483647',{waitUntil:'networkidle'});await alertCheck();await page.getByText('Không tìm thấy dữ liệu.',{exact:false}).first().waitFor();await shot('resource-404');check('Real API 404 rendered as accessible error');
    await page.goto(origin+`/admin/rank-seasons/${config.seasonId}`,{waitUntil:'networkidle'});await page.getByRole('heading',{name:'Xem trước kết quả chốt mùa'}).waitFor();
    await command('revoke');await page.getByRole('button',{name:'Làm mới trạng thái mùa',exact:true}).click();await alertCheck();
    assert.equal(await page.getByRole('heading',{name:'Xem trước kết quả chốt mùa'}).count(),0);assert.equal(await page.getByRole('button',{name:'Kiểm tra điều kiện hủy mùa',exact:true}).count(),0);await shot('revoked-detail-403');
    await page.goto(origin+'/admin/rank-seasons',{waitUntil:'networkidle'});await alertCheck();assert.equal(await page.getByRole('button',{name:'Tạo mùa',exact:true}).count(),0);assert.equal(await page.locator('tbody tr').count(),0);await shot('revoked-list-403');
    await command('restore');check('Current DB revocation returns 403; detail projection/list/actions removed');
    await page.getByRole('button',{name:'Thử lại',exact:true}).click();await page.getByRole('button',{name:'Tạo mùa',exact:true}).waitFor();
    await page.getByRole('button',{name:'Tạo mùa',exact:true}).click();const dialog=page.getByRole('dialog');
    await dialog.getByRole('combobox',{name:'Môn thể thao',exact:true}).selectOption(String(config.sportId));
    await dialog.getByLabel('Số mùa',{exact:true}).fill('99');await dialog.getByLabel('Tên mùa',{exact:true}).fill('Owned invalid request');
    await dialog.getByLabel('Bắt đầu (giờ địa phương)',{exact:true}).fill('2030-01-01T00:00');await dialog.getByLabel('Kết thúc (giờ địa phương)',{exact:true}).fill('2030-02-01T00:00');
    const invalidRequest=async r=>{if(r.request().method()==='POST'){const body=r.request().postDataJSON();return r.continue({postData:JSON.stringify({...body,seasonNumber:0})});}return r.fallback();};
    await page.route(api+'/rank-seasons',invalidRequest);await dialog.getByRole('button',{name:'Tạo mùa',exact:true}).click();await alertCheck();await page.getByText('Dữ liệu nhập không hợp lệ.',{exact:false}).waitFor();await shot('validation-400');await page.unroute(api+'/rank-seasons',invalidRequest);await dialog.getByRole('button',{name:'Hủy',exact:true}).click();check('Browser request-only invalid input receives real API 400; accessible validation error');
    let first=true,release;
    const gate=new Promise(r=>release=r);
    const timeoutRoute=async r=>{if(first){first=false;await gate;try{await r.abort('timedout');}catch{}}else await r.fallback();};
    await page.route(api+'/rank-seasons*',timeoutRoute);await page.goto(origin+'/admin/rank-seasons',{waitUntil:'domcontentloaded'});await page.getByRole('status').first().waitFor();await shot('loading');
    await page.getByRole('alert').filter({hasText:'quá thời gian chờ'}).waitFor({timeout:35000});await alertCheck();await shot('timeout');release();await page.unroute(api+'/rank-seasons*',timeoutRoute);
    await page.getByRole('button',{name:'Thử lại',exact:true}).focus();assert.ok(await page.getByRole('button',{name:'Thử lại',exact:true}).evaluate(e=>e===document.activeElement));await page.keyboard.press('Enter');await page.getByRole('button',{name:'Tạo mùa',exact:true}).waitFor();await page.getByRole('link',{name:/Xem chi tiết mùa/}).first().waitFor();await shot('retry-real-200');check('Real axios 30-second timeout via context-only hold; keyboard retry reaches real API');
    const aux=await command('aux');
    await page.goto(origin+`/admin/rank-seasons/${aux.seasonId}`,{waitUntil:'networkidle'});await page.getByRole('button',{name:'Kích hoạt mùa',exact:true}).click();
    await command('advance');const conflict=page.waitForResponse(r=>r.url()===api+`/rank-seasons/${aux.seasonId}/activate`&&r.status()===409);await page.getByRole('dialog').getByRole('button',{name:'Xác nhận',exact:true}).click();await conflict;await page.getByRole('alert').filter({hasText:'Dữ liệu hoặc điều kiện đã thay đổi'}).first().waitFor();await shot('stale-version-409');check('Actual concurrent activate/close commits cause stale UI activation 409 and refresh');
    await page.goto(origin+'/leaderboard',{waitUntil:'networkidle'});
    const sport=()=>page.getByRole('combobox',{name:/^Môn thể thao/}),season=()=>page.getByRole('combobox',{name:/Chọn mùa giải/});
    await sport().click();await page.getByRole('combobox',{name:'Tìm môn thể thao',exact:true}).fill(config.sportName);await page.keyboard.press('ArrowDown');await page.keyboard.press('Enter');
    await page.getByRole('navigation',{name:'Phân trang bảng xếp hạng',exact:true}).getByText('24 người chơi',{exact:false}).waitFor();
    await season().click();await page.getByRole('combobox',{name:'Tìm mùa theo tên hoặc số mùa',exact:true}).fill('2');await page.getByRole('option').first().waitFor();await page.keyboard.press('ArrowDown');await page.keyboard.press('Enter');
    await page.getByText('Lịch dự kiến — chưa có thành tích',{exact:true}).waitFor();assert.equal(await page.locator('tbody tr').count(),0);check('Sport and Season searchable combobox ArrowDown/Enter navigation on real API');
    let releaseOld;const oldGate=new Promise(r=>releaseOld=r);let delayed=false;
    const late=async r=>{if(!delayed){delayed=true;await oldGate;}try{await r.fallback();}catch{}};
    await page.route(api+`/season-rankings/seasons/${config.seasonId}/leaderboard*`,late);
    await season().click();await page.getByRole('combobox',{name:'Tìm mùa theo tên hoặc số mùa',exact:true}).fill(config.seasonName);await page.getByRole('option').filter({has:page.getByText(config.seasonName,{exact:true})}).click();await page.getByRole('status').first().waitFor();
    for(let i=0;i<100&&!delayed;i++)await page.waitForTimeout(20);assert.equal(delayed,true,'The real old-season request must actually be held');assert.equal(await page.locator('tbody tr').count(),0);
    await sport().click();await page.getByRole('option',{name:aux.name,exact:true}).click();
    const playerPager=()=>page.getByRole('navigation',{name:'Phân trang bảng xếp hạng',exact:true});
    await playerPager().getByText('0 người chơi',{exact:false}).waitFor();
    const delivered=page.waitForResponse(r=>r.url().includes(`/season-rankings/seasons/${config.seasonId}/leaderboard`)&&r.status()===200);
    releaseOld();await delivered;await page.unroute(api+`/season-rankings/seasons/${config.seasonId}/leaderboard*`,late);await page.waitForTimeout(300);
    assert.equal(await page.locator('tbody tr').count(),0);assert.ok((await sport().innerText()).includes(aux.name));await playerPager().getByText('0 người chơi',{exact:false}).waitFor();await shot('late-response-stays-on-aux');
    await sport().click();await page.getByRole('option',{name:config.sportName,exact:true}).click();await playerPager().getByText('24 người chơi',{exact:false}).waitFor();await shot('rapid-switch-stale-safe');check('Delayed real 24-player response cannot overwrite the 0-player auxiliary sport; switching back restores current board');
    assert.ok(evidence.requests.some(r=>r.status===400)&&evidence.requests.some(r=>r.status===404)&&evidence.requests.some(r=>r.status===409)&&evidence.requests.some(r=>r.status===403));
    assert.ok(evidence.requests.filter(r=>r.path.endsWith('/finalize-preview')).every(r=>r.method==='GET'));check('Preview browser traffic remains GET-only');
  } finally {await ctx.close();}
}
