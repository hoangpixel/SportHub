import assert from 'node:assert/strict';
import path from 'node:path';
import {readFile,writeFile} from 'node:fs/promises';

export async function runControlledFinalization({browser,config,evidence}) {
  const origin='http://localhost:5191',api=config.apiBase||'http://localhost:5190/api';
  for(const theme of config.stage==='controlled-scheduler'?['dark']:['light','dark'])for(const width of config.stage==='controlled-scheduler'?[390]:[1440,390]) {
    const context=await browser.newContext({viewport:{width,height:width===1440?900:844},locale:'vi-VN',colorScheme:theme});
    await context.addInitScript(theme=>localStorage.setItem('theme',theme),theme);
    await context.route('**/*',r=>[origin,'http://localhost:5190',new URL(api).origin].includes(new URL(r.request().url()).origin)?r.continue():r.abort());
    const page=await context.newPage();page.setDefaultTimeout(20000);
    page.on('response',r=>{if(r.url().startsWith(api))evidence.requests.push({method:r.request().method(),path:new URL(r.url()).pathname,status:r.status()});});
    const shot=async name=>{const file=`phase15-${config.stage}-${theme}-${width}-${name}.png`;await page.screenshot({path:path.join(config.folder,file),fullPage:true});evidence.captures.push(file);};
    await page.goto(origin+'/login',{waitUntil:'networkidle'});const form=page.locator('.auth-sign-in form');await form.getByLabel('Tên đăng nhập hoặc email',{exact:true}).fill(config.username);await form.getByLabel('Mật khẩu',{exact:true}).fill(config.password);await form.getByRole('button',{name:'Đăng nhập',exact:true}).click();await page.waitForURL(u=>u.pathname!='/login');
    await page.goto(origin+`/admin/rank-seasons/${config.seasonId}`,{waitUntil:'networkidle'});
    if(config.stage==='controlled-finalize'&&theme==='light'&&width===1440) {
      await page.getByRole('button',{name:'Chốt mùa giải',exact:true}).waitFor();await shot('controlled-enabled');
      const bodies=[];const endpoint=api+`/rank-seasons/${config.seasonId}/finalize`;
      page.on('request',r=>{if(r.url()===endpoint&&r.method()==='POST')bodies.push(r.postData());});
      await writeFile(path.join(config.folder,'transport-fault-arm.json'),JSON.stringify({seasonId:config.seasonId,enabled:true}));
      await page.getByRole('button',{name:'Chốt mùa giải',exact:true}).click();
      const dialog=page.getByRole('dialog');assert.equal(await dialog.getByRole('button',{name:'Xác nhận chốt mùa',exact:true}).isDisabled(),true);
      await dialog.getByLabel(/Nhập chính xác tên mùa/).fill(config.seasonName);await shot('confirmation');await dialog.getByRole('button',{name:'Xác nhận chốt mùa',exact:true}).click();
      await page.getByRole('alert').filter({hasText:'Kết quả ghi chưa được xác nhận'}).waitFor({timeout:80000});
      let fault;
      for(let attempt=0;attempt<100;attempt++){
        try{fault=JSON.parse(await readFile(path.join(config.folder,'transport-fault-result.json'),'utf8'));break;}
        catch(error){if(error.code!=='ENOENT')throw error;await new Promise(resolve=>setTimeout(resolve,100));}
      }
      assert.ok(fault,'The real upstream commit must be observed before retrying');
      assert.equal(fault.UpstreamStatus,200);assert.equal(fault.Outcome,'Finalized');assert.equal(fault.ResponseDroppedAfterCommit,true);
      await page.getByRole('dialog').waitFor({state:'hidden',timeout:70000});
      await page.getByRole('button',{name:'Đọc lại trạng thái',exact:true}).click();
      await page.getByRole('button',{name:'Gửi lại yêu cầu đã xác nhận',exact:true}).waitFor();await shot('lost-response-committed');
      const auditId=await page.evaluate(async({api,id})=>{const r=await fetch(`${api}/rank-seasons/${id}`,{headers:{Authorization:`Bearer ${localStorage.getItem('accessToken')}`}});return(await r.json()).finalizationAudit.id;},{api,id:config.seasonId});
      const retry=page.waitForResponse(r=>r.url()===api+`/rank-seasons/${config.seasonId}/finalize`&&r.status()===200);
      await page.getByRole('button',{name:'Gửi lại yêu cầu đã xác nhận',exact:true}).focus();await page.keyboard.press('Enter');const result=await(await retry).json();
      assert.equal(result.code,'AlreadyFinalized');assert.equal(result.auditId,auditId);assert.equal(bodies.length,2);assert.equal(bodies[0],bodies[1]);
      evidence.lostResponse={ServerCommitted:true,RetryOutcome:result.code,SameIntent:true,SameAudit:true};evidence.checks.push('Real UI finalize + lost response after actual COMMIT + identical-intent retry');
    }
    await page.getByText('Mùa đã chốt. Bản xem trước không thay thế thành tích cuối mùa đã lưu.',{exact:true}).waitFor();
    await shot('closed');await page.reload({waitUntil:'networkidle'});await page.getByText('Mùa đã chốt. Bản xem trước không thay thế thành tích cuối mùa đã lưu.',{exact:true}).waitFor();
    for(const [route,name]of [['/leaderboard','leaderboard'],['/profile','profile'],['/admin/rank-seasons/readiness','readiness'],['/admin/rank-seasons/scheduler','scheduler']]){
      const monitor=name==='scheduler'?page.waitForResponse(r=>r.url()===api+'/rank-seasons/scheduler'&&r.status()===200):null;
      await page.goto(origin+route,{waitUntil:'networkidle'});
      if(name==='leaderboard'){
        await page.getByRole('combobox',{name:/^Môn thể thao/}).click();await page.getByRole('option',{name:config.sportName,exact:true}).click();
        await page.getByRole('combobox',{name:/Chọn mùa giải/}).click();await page.getByRole('combobox',{name:'Tìm mùa theo tên hoặc số mùa',exact:true}).fill(config.seasonName);await page.getByRole('option').filter({has:page.getByText(config.seasonName,{exact:true})}).click();
        await page.getByRole('navigation',{name:'Phân trang bảng xếp hạng',exact:true}).getByText('24 người chơi',{exact:false}).waitFor();
      }
      if(monitor){const state=await(await monitor).json();if(config.stage==='controlled-scheduler')assert.equal(state.enabled,true);evidence.scheduler={Enabled:state.enabled,Scope:state.scopeSeasonIds};}
      await shot(name);
    }
    evidence.checks.push(`${theme}/${width}: CLOSED/reload/leaderboard/profile/readiness/scheduler`);await context.close();
  }
}
