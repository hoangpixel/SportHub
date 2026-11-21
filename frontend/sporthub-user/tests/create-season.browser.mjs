import {createServer} from 'vite';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import assert from 'node:assert/strict';
const require=createRequire(path.resolve('../../.local-database/rank-seasons-phase10/tools/package.json')),{chromium}=require('playwright');
const folder=path.resolve('../../.local-database/final-ui-polish/browser');await mkdir(folder,{recursive:true});
const server=await createServer({server:{host:'127.0.0.1',port:5198,strictPort:true}});await server.listen();
let browser;const results={scope:'OFFLINE_FIXTURE_ONLY_NO_API_OR_DATABASE',checks:[],screenshots:[],failures:[]};
try{
  browser=await chromium.launch({channel:'msedge',headless:true});
  for(const [width,theme] of [[1440,'light'],[1440,'dark'],[390,'light'],[390,'dark']]){
    const context=await browser.newContext({viewport:{width,height:850},colorScheme:theme,timezoneId:'Asia/Bangkok'});
    await context.addInitScript(theme=>document.addEventListener('DOMContentLoaded',()=>document.documentElement.classList.toggle('dark',theme==='dark')),theme);
    await context.route('**/*',r=>{const u=new URL(r.request().url());return u.origin==='http://127.0.0.1:5198'&&!u.pathname.startsWith('/api')?r.continue():r.abort();});
    const page=await context.newPage();page.setDefaultTimeout(12000);
    await page.goto('http://127.0.0.1:5198/tests/create-season.fixture.html');
    await page.getByRole('button',{name:'Mở tạo mùa'}).click();const dialog=page.getByRole('dialog');
    const submit=dialog.getByRole('button',{name:'Tạo mùa',exact:true});assert.equal(await submit.isDisabled(),true);assert.equal(await dialog.getByRole('option',{name:'Tất cả môn'}).count(),0);
    await dialog.getByLabel('Môn thể thao',{exact:true}).selectOption('901');await dialog.getByLabel('Số mùa',{exact:true}).fill('2');await dialog.getByLabel('Tên mùa giải',{exact:true}).fill('Mùa kiểm thử UI offline');
    await dialog.getByLabel('Bắt đầu (giờ địa phương)',{exact:true}).fill('2027-01-01T09:30');await dialog.getByLabel('Kết thúc (giờ địa phương)',{exact:true}).fill('2027-01-01T08:30');
    await dialog.getByRole('alert').filter({hasText:'kết thúc phải sau'}).waitFor();assert.equal(await submit.isDisabled(),true);
    await dialog.getByLabel('Kết thúc (giờ địa phương)',{exact:true}).fill('2027-02-01T09:30');assert.equal(await submit.isEnabled(),true);
    assert.ok((await dialog.innerText()).includes('Asia/Bangkok'));
    const footer=await submit.boundingBox();assert.ok(footer.y>=0&&footer.y+footer.height<=850);
    assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
    const file=`create-${width}-${theme}.png`;await page.screenshot({path:path.join(folder,file),fullPage:true});results.screenshots.push(file);
    await dialog.locator('form').evaluate(form=>{form.requestSubmit();form.requestSubmit();});await dialog.waitFor({state:'hidden'});
    const evidence=await page.evaluate(()=>window.createFixture);assert.equal(evidence.requests.length,1);assert.equal(evidence.created,1);assert.equal(evidence.requests[0].sportId,901);assert.equal(evidence.requests[0].startAt,'2027-01-01T02:30:00.000Z');assert.equal(evidence.requests[0].endAt,'2027-02-01T02:30:00.000Z');
    assert.equal(await page.getByRole('button',{name:'Mở tạo mùa'}).evaluate(el=>el===document.activeElement),true);
    await page.goto('http://127.0.0.1:5198/tests/create-season.fixture.html?empty=1');await page.getByRole('button',{name:'Mở tạo mùa'}).click();await page.getByRole('status').filter({hasText:'Chưa có môn'}).waitFor();assert.equal(await page.getByRole('button',{name:'Tạo mùa',exact:true}).isDisabled(),true);await page.keyboard.press('Escape');await page.getByRole('dialog').waitFor({state:'hidden'});
    results.checks.push(`${width}/${theme}: specific sport, field validation, local UTC, visible footer, single submit, no-sports, Escape/focus, no overflow`);await context.close();
  }
}catch(error){results.failures.push(String(error));process.exitCode=1;}
finally{await browser?.close();await server.close();await writeFile(path.join(folder,'create-results.json'),JSON.stringify(results,null,2));}
console.log(JSON.stringify(results,null,2));
