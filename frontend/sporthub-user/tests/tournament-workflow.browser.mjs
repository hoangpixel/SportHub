// Real DOM/Edge with an in-memory axios adapter. NEVER real API/MySQL evidence.
import {createServer} from 'vite';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import assert from 'node:assert/strict';
const require=createRequire(path.resolve('../../.local-database/rank-seasons-phase10/tools/package.json'));
const {chromium}=require('playwright');
const folder=path.resolve('../../.local-database/rank-seasons-p1-remediation/browser-mock');await mkdir(folder,{recursive:true});
const server=await createServer({server:{host:'127.0.0.1',port:5194,strictPort:true}});await server.listen();
const browser=await chromium.launch({channel:'msedge',headless:true});
const result={scope:'MOCK_ONLY_BROWSER_NO_API_OR_DATABASE',checks:[],screenshots:[],failures:[],apiNetworkRequests:[]};
try{
  for(const [theme,width] of [['light',1440],['dark',390]]){
    const context=await browser.newContext({viewport:{width,height:900},colorScheme:theme,locale:'vi-VN'});
    await context.addInitScript(theme=>{document.addEventListener('DOMContentLoaded',()=>document.documentElement.classList.toggle('dark',theme==='dark'));},theme);
    await context.route('**/*',r=>{const u=new URL(r.request().url());if(u.origin==='http://localhost:5194'&&!u.pathname.startsWith('/api/'))return r.continue();result.apiNetworkRequests.push(u.pathname);return r.abort();});
    const page=await context.newPage();page.setDefaultTimeout(15000);page.setDefaultNavigationTimeout(60000);
    const shot=async name=>{const file=`${theme}-${width}-${name}.png`;await page.screenshot({path:path.join(folder,file),fullPage:true});result.screenshots.push(file);};
    await page.goto('http://localhost:5194/tests/tournament-workflow.fixture.html',{waitUntil:'networkidle'});
    await page.getByRole('button',{name:'Mở trận thử',exact:true}).click();const dialog=page.getByRole('dialog');
    await dialog.getByLabel('Người chơi #1',{exact:true}).check();await dialog.getByLabel('Người chơi #2',{exact:true}).check();assert.equal(await dialog.getByLabel(/Người chơi #3/).isDisabled(),true);
    await shot('selected-start-roster');
    if(theme==='dark')await page.evaluate(()=>window.fixture.failStart=true);
    await dialog.getByRole('button',{name:'Xác nhận bắt đầu trận',exact:true}).dblclick();
    if(theme==='dark'){
      await dialog.getByRole('alert').filter({hasText:'Dữ liệu hoặc điều kiện'}).waitFor();assert.equal(await dialog.getByRole('button',{name:'Xác nhận bắt đầu trận',exact:true}).isDisabled(),true);await shot('stale-start-409');
      await page.evaluate(()=>{window.fixture.failStart=false;window.fixture.match.status='IN_PROGRESS';window.fixture.match.selectedUserIds=[1,2];});
      await dialog.getByRole('button',{name:'Đọc lại trạng thái trận',exact:true}).click();await dialog.getByLabel('Loại kết quả',{exact:true}).selectOption('FORFEIT');await dialog.getByLabel('Đội bỏ cuộc',{exact:true}).selectOption('10');await dialog.getByLabel('Lý do (1–500 ký tự)',{exact:true}).fill('Bỏ cuộc theo xác nhận');
    }else{
      await dialog.getByText(/Đang thi đấu ·/).waitFor();await dialog.getByLabel('Tỉ số đội #10',{exact:true}).fill('2');await dialog.getByLabel('Tỉ số đội #20',{exact:true}).fill('2');
      await dialog.getByRole('button',{name:'Xác nhận ghi kết quả',exact:true}).click();await dialog.getByRole('alert').filter({hasText:'Trận hòa'}).waitFor();
      await dialog.getByLabel('Đội thắng phân định',{exact:true}).selectOption('20');await dialog.getByLabel('Hình thức phân định',{exact:true}).fill('Luân lưu');
      await shot('draw-tie-break');
    }
    await dialog.getByRole('button',{name:'Xác nhận ghi kết quả',exact:true}).click();await dialog.getByText(/Kết quả đã được ghi nhận bất biến/).waitFor();await shot('completed');
    const writes=await page.evaluate(()=>window.fixture.requests.filter(r=>r.method==='post'));
    assert.equal(writes.filter(r=>r.path.endsWith('/start')).length,1);assert.equal(writes.filter(r=>r.path.endsWith('/result')).length,1);
    const command=writes.find(r=>r.path.endsWith('/result')).body;assert.equal(command.kind,theme==='light'?'NORMAL':'FORFEIT');if(theme==='light')assert.equal(command.tieBreakWinnerTeamId,20);else assert.equal(command.team1Score,undefined);
    await page.keyboard.press('Escape');await dialog.waitFor({state:'hidden'});assert.equal(await page.getByRole('button',{name:'Mở trận thử',exact:true}).evaluate(e=>e===document.activeElement),true);
    await page.goto('http://localhost:5194/tests/tournament-workflow.fixture.html?screen=registration',{waitUntil:'networkidle'});
    await page.getByLabel('Mã đội',{exact:true}).fill('44');await page.getByLabel('Mã thành viên đề cử, phân cách bằng dấu phẩy',{exact:true}).fill('4,5');await page.getByRole('button',{name:'Đăng ký đội',exact:true}).click();await page.getByRole('button',{name:'Duyệt và chốt đội #44',exact:true}).waitFor();
    await page.getByRole('button',{name:'Duyệt và chốt đội #44',exact:true}).click();
    const approved=page.getByRole('listitem').filter({has:page.getByRole('heading',{name:'Đội #44',exact:true})});
    await approved.getByText('Đã duyệt',{exact:true}).waitFor();
    await approved.getByText('Đề cử 2 vận động viên',{exact:true}).waitFor();
    assert.equal(await approved.getByRole('list',{name:'Vận động viên đề cử'}).getByRole('listitem').count(),2);
    assert.equal(await approved.getByRole('list',{name:'Vận động viên đã chốt'}).getByRole('listitem').count(),2);
    assert.equal(await page.getByRole('button',{name:'Sửa đề cử đội #44',exact:true}).count(),0);await shot('frozen-registration');
    assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
    await page.evaluate(()=>window.fixture.denied=true);await page.getByRole('button',{name:'Đọc lại danh sách đăng ký',exact:true}).click();await page.getByRole('alert').filter({hasText:'không còn quyền'}).waitFor();assert.equal(await approved.count(),0);await shot('revoked-403');
    assert.deepEqual(await page.evaluate(()=>window.fixture.unknown),[]);result.checks.push(`${theme}/${width}: roster/start/double-click/result/tie-break or forfeit/stale/registration freeze/403/Escape-focus/overflow`);await context.close();
  }
  assert.deepEqual(result.apiNetworkRequests,[]);
}catch(error){result.failures.push(error.message);process.exitCode=1;}
finally{await browser.close();await server.close();await writeFile(path.join(folder,'results.json'),JSON.stringify(result,null,2));}
