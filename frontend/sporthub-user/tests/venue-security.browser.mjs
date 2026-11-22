// Edge + actual VenueDetailPage + mocked transport ONLY; no backend/database.
import {createServer} from 'vite';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import assert from 'node:assert/strict';
const require=createRequire(path.resolve('../../.local-database/rank-seasons-phase10/tools/package.json'));
const {chromium}=require('playwright');
const folder=path.resolve('../../.local-database/rank-seasons-a05-remediation/browser-mock');await mkdir(folder,{recursive:true});
const server=await createServer({server:{host:'127.0.0.1',port:5195,strictPort:true}});await server.listen();
const browser=await chromium.launch({channel:'msedge',headless:true});
const result={scope:'MOCK_ONLY_NO_API_NO_DATABASE',checks:[],screenshots:[],failures:[],unexpectedNetwork:[]};
try{
  for(const [theme,width] of [['light',1440],['dark',390]]){
    const context=await browser.newContext({viewport:{width,height:1000},colorScheme:theme,locale:'vi-VN'});
    await context.addInitScript(theme=>{document.addEventListener('DOMContentLoaded',()=>document.documentElement.classList.toggle('dark',theme==='dark'));},theme);
    await context.route('**/*',route=>{const u=new URL(route.request().url());if(u.origin==='http://localhost:5195'&&!u.pathname.startsWith('/api/'))return route.continue();result.unexpectedNetwork.push(u.pathname);return route.abort();});
    const page=await context.newPage();await page.goto('http://localhost:5195/tests/venue-security.fixture.html',{waitUntil:'networkidle'});
    await page.getByRole('heading',{name:'Cơ sở kiểm thử offline',exact:true}).waitFor();
    assert.equal(await page.evaluate(()=>window.securityFixture.requests.filter(r=>r.method!=='get').length),0,'initialization must be read only despite newer local metadata');
    await page.getByRole('tab',{name:/Tiện ích/}).click();
    const enable=page.getByRole('button',{name:'Bật tất cả',exact:true});await enable.dblclick();
    await page.waitForFunction(()=>window.securityFixture.requests.filter(r=>r.method==='put').length===1);
    await page.locator('fieldset[aria-busy="false"]').waitFor();
    assert.equal(await page.evaluate(()=>window.securityFixture.requests.filter(r=>r.method==='put').length),1);
    await page.locator('.swal2-container').waitFor({state:'hidden'});
    const before=await page.getByRole('switch').evaluateAll(nodes=>nodes.map(n=>n.getAttribute('aria-checked')));
    await page.evaluate(()=>window.securityFixture.denied=true);
    await page.getByRole('button',{name:'Tắt tất cả',exact:true}).click();
    await page.getByRole('tabpanel',{name:/Tiện ích/}).getByRole('alert').filter({hasText:'Bạn không có quyền cập nhật cơ sở này'}).waitFor();
    assert.deepEqual(await page.getByRole('switch').evaluateAll(nodes=>nodes.map(n=>n.getAttribute('aria-checked'))),before,'denied changes must not appear saved');
    assert.deepEqual(await page.evaluate(()=>[localStorage.getItem('accessToken'),localStorage.getItem('user')]),['synthetic-browser-session','synthetic-browser-user']);
    assert.equal(await page.evaluate(()=>window.securityFixture.fetches.length),0);
    assert.equal(await page.evaluate(()=>window.securityFixture.requests.some(r=>r.url.includes('/auth/'))),false);
    const shot=`${theme}-${width}-permission-denied.png`;await page.screenshot({path:path.join(folder,shot),fullPage:true});result.screenshots.push(shot);
    result.checks.push(`${theme}/${width}: no initialization write; duplicate action one PUT; 403 no identity switch, retry or false saved state; accessible alert`);
    await context.close();
  }
}catch(error){result.failures.push(error.message);process.exitCode=1;}
finally{await writeFile(path.join(folder,'results.json'),JSON.stringify(result,null,2));await browser.close();await server.close();}
if(result.failures.length)throw Error(result.failures.join('; '));
