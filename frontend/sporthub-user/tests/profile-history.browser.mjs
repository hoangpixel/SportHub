// Edge DOM QA against explicitly isolated fixtures. Not real API/MySQL E2E evidence.
import {createServer} from 'vite';
import {createRequire} from 'node:module';
import {mkdir,writeFile} from 'node:fs/promises';
import path from 'node:path';
import assert from 'node:assert/strict';
const require=createRequire(path.resolve('../../.local-database/rank-seasons-phase10/tools/package.json'));
const {chromium}=require('playwright');
const folder=path.resolve('../../.local-database/personal-match-history-offline/browser');await mkdir(folder,{recursive:true});
const server=await createServer({server:{host:'127.0.0.1',port:5197,strictPort:true}});await server.listen();
let browser;const results={scope:'OFFLINE_FIXTURE_ONLY_NO_API_OR_MYSQL',checks:[],screenshots:[],failures:[]};
try{
  browser=await chromium.launch({channel:'msedge',headless:true});
  for(const [width,theme] of [[1440,'light'],[1440,'dark'],[820,'light'],[390,'light'],[390,'dark']]){
    const context=await browser.newContext({viewport:{width,height:1000},colorScheme:theme,locale:'vi-VN'});
    await context.addInitScript(theme=>document.addEventListener('DOMContentLoaded',()=>document.documentElement.classList.toggle('dark',theme==='dark')),theme);
    await context.route('**/*',route=>{
      const url=new URL(route.request().url());
      if(url.origin==='http://127.0.0.1:5197'&&!url.pathname.startsWith('/api'))return route.continue();
      return route.abort();
    });
    const page=await context.newPage();page.setDefaultTimeout(12000); const rows=()=>page.getByRole(width<1280?'article':'table');
    await page.goto('http://127.0.0.1:5197/tests/profile-history.fixture.html',{waitUntil:'networkidle'});
    await rows().getByText('Trận #900',{exact:true}).waitFor();
    assert.ok((await page.evaluate(()=>window.historyFixture.requests.filter(r=>r.url==='/ranked-matches/me'))).every(r=>r.params.sportId==null&&r.params.rankSeasonId==null));
    await page.getByRole('combobox',{name:/Chọn môn thể thao/}).click();
    await page.getByRole('option',{name:'Môn thử offline',exact:true}).click();
    await page.waitForFunction(()=>window.historyFixture.requests.some(r=>r.url==='/ranked-matches/me'&&r.params.sportId===901&&r.params.rankSeasonId===901));
    await rows().getByText('Trận #900',{exact:true}).waitFor();
    await rows().getByText('Chưa xác minh Elo',{exact:true}).waitFor();
    const pager=page.getByRole('navigation',{name:'Phân trang lịch sử trận đấu'});
    await pager.getByRole('button',{name:'Sau'}).click();await rows().getByText('Trận #910',{exact:true}).waitFor();assert.equal(await rows().getByText('Trận #900',{exact:true}).count(),0);
    await page.getByLabel('Kết quả trận đấu').selectOption('DRAW');await rows().getByText('Trận #900',{exact:true}).waitFor();
    assert.ok((await rows().getByText('Thắng tie-break · Elo tính hòa',{exact:true}).count())>0);
    await rows().getByRole('button',{name:'Bậc Sắt',exact:true}).first().click();
    const matchPreview=page.getByRole('dialog',{name:'Bậc Sắt',exact:true});await matchPreview.waitFor();assert.equal(await matchPreview.evaluate(el=>el.closest('table')===null),true);await page.keyboard.press('Escape');await matchPreview.waitFor({state:'hidden'});
    assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
    let file=`${width}-${theme}-matches.png`;await page.screenshot({path:path.join(folder,file),fullPage:true});results.screenshots.push(file);
    await page.evaluate(()=>window.historyFixture.fail=true);await page.getByLabel('Kết quả trận đấu').selectOption('LOSS');await page.getByRole('alert').waitFor();
    await page.evaluate(()=>window.historyFixture.fail=false);await page.getByRole('button',{name:'Thử lại',exact:true}).click();await rows().getByText('Trận #900',{exact:true}).waitFor();
    assert.ok((await page.evaluate(()=>window.historyFixture.requests.filter(r=>r.url==='/ranked-matches/me'))).every(r=>r.method==='get'&&(!r.params.sportId||r.params.sportId===901)));
    await page.goto('http://127.0.0.1:5197/tests/profile-history.fixture.html?screen=seasons',{waitUntil:'networkidle'});
    await page.getByRole('button',{name:/Xem chi tiết Mùa thử 901/}).first().waitFor();
    await page.getByRole('button',{name:'Bậc Sắt',exact:true}).first().click();const seasonPreview=page.getByRole('dialog',{name:'Bậc Sắt',exact:true});await seasonPreview.waitFor();assert.equal(await seasonPreview.evaluate(el=>el.closest('[data-slot="card"]')===null),true);await page.keyboard.press('Escape');await seasonPreview.waitFor({state:'hidden'});
    if(width<1280){assert.equal(await page.getByRole('table').count(),0);assert.equal(await page.getByRole('article').count(),3);}
    else assert.equal(await page.getByRole('table').count(),1);
    assert.equal(await page.evaluate(()=>document.documentElement.scrollWidth>innerWidth),false);
    file=`${width}-${theme}-seasons.png`;await page.screenshot({path:path.join(folder,file),fullPage:true});results.screenshots.push(file);
    await page.getByRole('combobox',{name:/Chọn mùa giải/}).click();
    const input=page.getByRole('combobox',{name:'Tìm mùa theo tên hoặc số mùa'});await input.fill('902');await page.waitForTimeout(350);await input.press('ArrowDown');await input.press('Enter');
    await page.getByRole('button',{name:/Xem chi tiết Mùa thử 902/}).first().waitFor();
    assert.equal(await page.getByRole('button',{name:/Xem chi tiết Mùa thử 901/}).count(),0);
    await page.getByRole('combobox',{name:/Chọn môn thể thao/}).click();await page.getByRole('option',{name:'Môn thử offline',exact:true}).click();
    await page.getByRole('button',{name:/Xem chi tiết Mùa thử 901/}).first().waitFor();
    await page.getByRole('combobox',{name:/Chọn môn thể thao/}).click();await page.getByRole('option',{name:'Tất cả môn thể thao',exact:true}).click();
    await page.getByRole('button',{name:/Xem chi tiết Mùa thử 901/}).first().waitFor();
    assert.ok((await page.evaluate(()=>window.historyFixture.requests)).every(r=>r.method==='get'));
    results.checks.push(`${width}/${theme}: pagination, result filter, tie-break, missing Elo, error/retry, season cards/table, keyboard combobox, no page overflow, GET-only`);
    await context.close();
  }
}catch(error){results.failures.push(String(error));process.exitCode=1;}
finally{await browser?.close();await server.close();await writeFile(path.join(folder,'results.json'),JSON.stringify(results,null,2));}
console.log(JSON.stringify(results,null,2));
