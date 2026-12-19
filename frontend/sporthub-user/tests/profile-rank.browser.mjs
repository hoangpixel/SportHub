import {createServer} from 'vite';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import assert from 'node:assert/strict';
const require=createRequire(path.resolve('../../.local-database/rank-seasons-phase10/tools/package.json')),{chromium}=require('playwright');
const folder=path.resolve('../../.local-database/profile-rank-emblems/browser');await mkdir(folder,{recursive:true});
const server=await createServer({server:{host:'127.0.0.1',port:5199,strictPort:true}});await server.listen();
let browser;const results={scope:'OFFLINE_FIXTURE_NO_API_OR_MYSQL',checks:[],screenshots:[],failures:[]};
try{
  browser=await chromium.launch({channel:'msedge',headless:true});
  for(const [width,theme] of [[1440,'light'],[1440,'dark'],[390,'light'],[390,'dark']]){
    const context=await browser.newContext({viewport:{width,height:1000},colorScheme:theme});
    await context.addInitScript(theme=>document.addEventListener('DOMContentLoaded',()=>document.documentElement.classList.toggle('dark',theme==='dark')),theme);
    await context.route('**/*',r=>{const u=new URL(r.request().url());return u.origin==='http://127.0.0.1:5199'&&!u.pathname.startsWith('/api')?r.continue():r.abort();});
    const page=await context.newPage();page.setDefaultTimeout(12000);
    await page.goto('http://127.0.0.1:5199/tests/profile-rank.fixture.html',{waitUntil:'networkidle'});
    const summary=page.getByRole('region',{name:'Xếp hạng hiện tại'});await summary.locator('.elo-value').waitFor();assert.match(await summary.locator('.elo-value').textContent(),/23$/);
    assert.ok((await summary.locator('img').getAttribute('src')).endsWith('sat.png'));
    const chooseSport=async name=>{await summary.getByRole('combobox',{name:/Môn xếp hạng hiện tại/}).click();await page.getByRole('option',{name,exact:true}).click();};
    await chooseSport('Môn API B');assert.match(await summary.locator('.elo-value').textContent(),/600$/);assert.ok((await summary.locator('img').getAttribute('src')).endsWith('kimcuong.png'));
    await chooseSport('Môn chưa có rank');await summary.getByText('Chưa có xếp hạng',{exact:true}).waitFor();assert.equal(await summary.locator('.elo-value').count(),0);assert.equal(await summary.locator('img').count(),0);
    await chooseSport('Môn API A');
    if(width>=1280){const centers=await summary.evaluate(el=>{const left=el.previousElementSibling.getBoundingClientRect(),right=el.getBoundingClientRect();return [left.y+left.height/2,right.y+right.height/2];});assert.ok(Math.abs(centers[0]-centers[1])<2);}
    const gallery=page.getByRole('region',{name:'Mười logo rank'});await gallery.scrollIntoViewIfNeeded();
    await page.waitForFunction(()=>[...document.querySelectorAll('section[aria-label="Mười logo rank"] img')].every(img=>img.complete&&img.naturalWidth>0));
    assert.equal(await gallery.locator('img').count(),10);
    assert.ok(await gallery.locator('img').evaluateAll(images=>images.every(img=>getComputedStyle(img).objectFit==='contain'&&img.parentElement.getBoundingClientRect().width===88&&img.parentElement.getBoundingClientRect().height===88)));
    assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
    const file=`rank-${width}-${theme}.png`;await page.screenshot({path:path.join(folder,file),fullPage:true});results.screenshots.push(file);
    await summary.locator('img').dispatchEvent('error');assert.equal(await summary.locator('img').count(),0);
    assert.ok((await page.evaluate(()=>window.rankFixture.requests)).every(r=>r.method==='get'));
    await page.goto('http://127.0.0.1:5199/tests/profile-rank.fixture.html?empty=1',{waitUntil:'networkidle'});await page.getByText('Chưa có xếp hạng',{exact:true}).waitFor();
    assert.equal(await page.getByRole('region',{name:'Xếp hạng hiện tại'}).locator('.elo-value').count(),0);
    results.checks.push(`${width}/${theme}: live 23, per-sport 600, all 10 real images, object-contain, fixed size, broken-image fallback, empty rank, no overflow, GET-only`);await context.close();
  }
}catch(error){results.failures.push(String(error));process.exitCode=1;}
finally{await browser?.close();await server.close();await writeFile(path.join(folder,'results.json'),JSON.stringify(results,null,2));}
console.log(JSON.stringify(results,null,2));
