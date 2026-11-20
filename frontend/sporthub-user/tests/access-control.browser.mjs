import {createServer} from 'vite';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import assert from 'node:assert/strict';
const require=createRequire(path.resolve('../../.local-database/rank-seasons-phase10/tools/package.json')),{chromium}=require('playwright');
const folder=path.resolve('../../.local-database/roles-permissions-offline/browser');await mkdir(folder,{recursive:true});
const server=await createServer({server:{host:'127.0.0.1',port:5201,strictPort:true}});await server.listen();let browser;
const results={scope:'OFFLINE_MOCK_ONLY_NO_API_OR_DATABASE',checks:[],screenshots:[],failures:[]};
try{
  browser=await chromium.launch({channel:'msedge',headless:true});
  for(const [width,theme] of [[1440,'light'],[390,'dark']]){
    const context=await browser.newContext({viewport:{width,height:1000},colorScheme:theme});await context.addInitScript(theme=>document.addEventListener('DOMContentLoaded',()=>document.documentElement.classList.toggle('dark',theme==='dark')),theme);
    await context.route('**/*',r=>{const u=new URL(r.request().url());return u.origin==='http://127.0.0.1:5201'&&!u.pathname.startsWith('/api')?r.continue():r.abort();});
    const page=await context.newPage();page.setDefaultTimeout(12000);
    await page.goto('http://127.0.0.1:5201/tests/access-control.fixture.html',{waitUntil:'networkidle'});
    await page.getByRole('button',{name:'MANUAL_SEASON_MANAGER',exact:true}).click();
    assert.equal(await page.getByRole('checkbox',{name:/EXPORT_REPORT/}).isChecked(),true);
    await page.getByLabel('Tìm quyền',{exact:true}).fill('FINALIZE');await page.getByRole('checkbox',{name:/FINALIZE_RANK_SEASONS/}).check();await page.getByRole('button',{name:'Lưu phân quyền',exact:true}).click();
    await page.getByRole('button',{name:'Xác nhận lưu',exact:true}).click();await page.getByRole('status').filter({hasText:'Đã cập nhật quyền'}).waitFor();
    const writes=await page.evaluate(()=>window.accessFixture.requests.filter(r=>r.method==='put'));assert.equal(writes.length,1);assert.deepEqual(writes[0].body.permissions.sort(),['EXPORT_REPORT','FINALIZE_RANK_SEASONS','MANAGE_RANK_SEASONS']);assert.deepEqual(writes[0].body.expectedPermissions.sort(),['EXPORT_REPORT','MANAGE_RANK_SEASONS']);
    await page.getByRole('checkbox',{name:/FINALIZE_RANK_SEASONS/}).uncheck();await page.getByRole('button',{name:'Lưu phân quyền',exact:true}).click();await page.getByRole('button',{name:'Hủy',exact:true}).click();assert.equal((await page.evaluate(()=>window.accessFixture.requests.filter(r=>r.method==='put'))).length,1);
    await page.locator('.swal2-container').waitFor({state:'detached'});
    const file=`permissions-${width}-${theme}.png`;await page.screenshot({path:path.join(folder,file),fullPage:true});results.screenshots.push(file);assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
    await page.evaluate(()=>window.accessFixture.forbid=true);await page.getByRole('button',{name:'Lưu phân quyền',exact:true}).click();await page.getByRole('button',{name:'Xác nhận lưu',exact:true}).click();await page.getByRole('alert').filter({hasText:'Quyền đã bị thu hồi'}).waitFor();assert.equal(await page.getByRole('checkbox').count(),0);
    await page.goto('http://127.0.0.1:5201/tests/access-control.fixture.html?users=1',{waitUntil:'networkidle'});
    await page.getByRole('button',{name:'Vai trò',exact:true}).click();const dialog=page.getByRole('dialog',{name:'Phân vai trò'});await dialog.waitFor();
    const manual=dialog.getByRole('button',{name:/MANUAL_SEASON_MANAGER/});assert.equal(await manual.getAttribute('aria-pressed'),'true');
    await dialog.getByRole('button',{name:/Quản trị/}).click();await dialog.getByRole('button',{name:'Lưu vai trò',exact:true}).click();await page.getByRole('button',{name:'Xác nhận cập nhật',exact:true}).click();await dialog.waitFor({state:'hidden'});
    const assignment=await page.evaluate(()=>window.accessFixture.requests.find(r=>r.url==='/admin/users/902/roles'));assert.deepEqual(assignment.body.roles.sort(),['ADMIN','MANUAL_SEASON_MANAGER','USER']);assert.deepEqual(assignment.body.expectedRoles.sort(),['MANUAL_SEASON_MANAGER','USER']);
    results.checks.push(`${width}/${theme}: dynamic permissions, search/filter preservation, sensitive confirm/cancel, 403 clears data, authoritative user roles, full replacement, no overflow`);await context.close();
  }
}catch(error){results.failures.push(String(error));process.exitCode=1;}
finally{await browser?.close();await server.close();await writeFile(path.join(folder,'results.json'),JSON.stringify(results,null,2));}
console.log(JSON.stringify(results,null,2));
